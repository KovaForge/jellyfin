(function () {
    "use strict";

    function credentials() {
        try {
            return JSON.parse(localStorage.getItem("jellyfin_credentials") || "{}");
        } catch (_) {
            return {};
        }
    }

    function currentServer() {
        var servers = credentials().Servers || [];
        return servers.find(function (server) { return server.AccessToken && server.UserId; }) || servers[0];
    }

    function deviceId() {
        var id = localStorage.getItem("kovaforge_profile_device_id");
        if (!id) {
            id = "kovaforge-profile-" + Math.random().toString(36).slice(2) + Date.now().toString(36);
            localStorage.setItem("kovaforge_profile_device_id", id);
        }
        return id;
    }

    function authHeaders() {
        return {
            "Content-Type": "application/json",
            "Authorization": "MediaBrowser Client=\"Jellyfin Web\", Device=\"Profile Switcher\", DeviceId=\"" + deviceId() + "\", Version=\"12.4\""
        };
    }

    function finishSwitch(result) {
        var stored = credentials();
        stored.Servers = stored.Servers || [];
        var server = stored.Servers.find(function (item) { return item.Id === result.ServerId; });
        if (!server) {
            server = { Id: result.ServerId, ManualAddress: window.location.origin, LastConnectionMode: 2 };
            stored.Servers.push(server);
        }
        server.AccessToken = result.AccessToken;
        server.UserId = result.User.Id;
        server.DateLastAccessed = Date.now();
        localStorage.setItem("jellyfin_credentials", JSON.stringify(stored));
        window.location.hash = "#/home.html";
        window.location.reload();
    }

    async function switchWithQuickConnect(user) {
        var initiate = await fetch(new URL("../QuickConnect/Initiate", window.location.href), {
            method: "POST",
            headers: authHeaders()
        });
        if (!initiate.ok) {
            window.alert("Quick Connect is not available on this server.");
            return;
        }
        var request = await initiate.json();

        var overlay = document.createElement("div");
        overlay.style.cssText = "position:fixed;inset:0;z-index:10000;display:flex;align-items:center;justify-content:center;background:rgba(0,0,0,.72)";
        var card = document.createElement("div");
        card.style.cssText = "max-width:26rem;margin:1rem;padding:2rem;border-radius:1rem;background:#202020;color:#fff;text-align:center;box-shadow:0 18px 60px rgba(0,0,0,.55)";
        var title = document.createElement("div");
        title.textContent = "Switch to " + user.Name;
        title.style.cssText = "font-size:1.4rem;font-weight:600";
        var instructions = document.createElement("p");
        instructions.textContent = "Open Jellyfin on your phone while signed in as " + user.Name + ", choose Quick Connect, and enter this code:";
        var code = document.createElement("div");
        code.textContent = request.Code;
        code.style.cssText = "margin:1.25rem 0;font-size:3rem;font-weight:700;letter-spacing:.35rem";
        var status = document.createElement("p");
        status.textContent = "Waiting for authorisation…";
        var cancel = document.createElement("button");
        cancel.type = "button";
        cancel.textContent = "Cancel";
        cancel.style.cssText = "margin-top:1rem;padding:.65rem 1.2rem;border:1px solid rgba(255,255,255,.3);border-radius:.5rem;background:transparent;color:#fff;cursor:pointer";
        card.append(title, instructions, code, status, cancel);
        overlay.appendChild(card);
        document.body.appendChild(overlay);

        var cancelled = false;
        cancel.onclick = function () {
            cancelled = true;
            overlay.remove();
        };

        for (var attempt = 0; attempt < 150 && !cancelled; attempt++) {
            await new Promise(function (resolve) { setTimeout(resolve, 2000); });
            if (cancelled) {
                return;
            }
            var stateResponse = await fetch(new URL("../QuickConnect/Connect?secret=" + encodeURIComponent(request.Secret), window.location.href), {
                headers: authHeaders()
            });
            if (!stateResponse.ok) {
                continue;
            }
            var state = await stateResponse.json();
            if (!state.Authenticated) {
                continue;
            }
            var authResponse = await fetch(new URL("../Users/AuthenticateWithQuickConnect", window.location.href), {
                method: "POST",
                headers: authHeaders(),
                body: JSON.stringify({ Secret: request.Secret })
            });
            overlay.remove();
            if (!authResponse.ok) {
                window.alert("Quick Connect authorisation failed. Please try again.");
                return;
            }
            var result = await authResponse.json();
            if (result.User.Id !== user.Id) {
                window.alert("That Quick Connect code was authorised by " + result.User.Name + ", not " + user.Name + ".");
                return;
            }
            finishSwitch(result);
            return;
        }
        if (!cancelled) {
            overlay.remove();
            window.alert("Quick Connect timed out. Please try again.");
        }
    }

    async function switchProfile(user) {
        if (user.Policy && user.Policy.IsAdministrator) {
            await switchWithQuickConnect(user);
            return;
        }
        var response = await fetch(new URL("../Users/AuthenticateByName", window.location.href), {
            method: "POST",
            headers: authHeaders(),
            body: JSON.stringify({ Username: user.Name, Pw: "" })
        });
        if (!response.ok) {
            window.alert("Could not switch to " + user.Name + ".");
            return;
        }
        finishSwitch(await response.json());
    }

    function menuItem(template, text, onClick, indent) {
        var item = template.cloneNode(true);
        item.removeAttribute("href");
        item.removeAttribute("id");
        item.textContent = text;
        item.style.cursor = "pointer";
        if (indent) {
            item.style.paddingLeft = "3.5rem";
        }
        item.addEventListener("click", function (event) {
            event.preventDefault();
            event.stopPropagation();
            onClick();
        }, true);
        return item;
    }

    function insertIntoUserMenu(users) {
        if (document.getElementById("kovaforge-switch-user")) {
            return;
        }
        var items = Array.from(document.querySelectorAll("[role=menuitem], li, a, button"));
        var signOut = items.find(function (item) { return item.textContent.trim() === "Sign Out"; });
        var profile = items.find(function (item) { return item.textContent.trim() === "Profile"; });
        if (!signOut || !profile) {
            return;
        }
        var menu = signOut.closest("[role=menu], ul") || signOut.parentElement;
        if (!menu) {
            return;
        }

        var currentId = (currentServer() || {}).UserId;
        var section = document.createElement("div");
        section.id = "kovaforge-switch-user";
        var heading = menuItem(profile, "Switch User", function () {}, false);
        heading.style.fontWeight = "600";
        heading.style.cursor = "default";
        section.appendChild(heading);
        users.forEach(function (user) {
            section.appendChild(menuItem(profile, (user.Id === currentId ? "✓ " : "") + user.Name, function () {
                if (user.Id !== currentId) {
                    switchProfile(user);
                }
            }, true));
        });
        menu.insertBefore(section, signOut);
    }

    async function init() {
        if (!currentServer()) {
            return;
        }
        var response = await fetch(new URL("../Users/Public", window.location.href));
        if (!response.ok) {
            return;
        }
        var users = await response.json();
        if (!Array.isArray(users) || users.length < 2) {
            return;
        }
        var order = { Parents: 0, Lionel: 1, Khloe: 2 };
        users.sort(function (a, b) {
            return (order[a.Name] ?? 99) - (order[b.Name] ?? 99) || a.Name.localeCompare(b.Name);
        });
        insertIntoUserMenu(users);
        new MutationObserver(function () { insertIntoUserMenu(users); })
            .observe(document.body, { childList: true, subtree: true });
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();
