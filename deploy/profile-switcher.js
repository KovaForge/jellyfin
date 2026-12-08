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

    async function switchProfile(user) {
        var password = "";
        if (user.Policy && user.Policy.IsAdministrator) {
            password = window.prompt("Password for " + user.Name);
            if (password === null) {
                return;
            }
        }

        var response = await fetch(new URL("../Users/AuthenticateByName", window.location.href), {
            method: "POST",
            headers: {
                "Content-Type": "application/json",
                "Authorization": "MediaBrowser Client=\"Jellyfin Web\", Device=\"Profile Switcher\", DeviceId=\"" + deviceId() + "\", Version=\"12.4\""
            },
            body: JSON.stringify({ Username: user.Name, Pw: password })
        });
        if (!response.ok) {
            window.alert("Could not switch to " + user.Name + ". Check the password and try again.");
            return;
        }

        var result = await response.json();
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
