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

        var response = await fetch("Users/AuthenticateByName", {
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

    async function init() {
        if (!currentServer() || document.getElementById("kovaforge-profile-switcher")) {
            return;
        }

        var response = await fetch("Users/Public");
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

        var currentId = (currentServer() || {}).UserId;
        var current = users.find(function (user) { return user.Id === currentId; });
        var root = document.createElement("div");
        root.id = "kovaforge-profile-switcher";
        root.style.cssText = "position:fixed;right:1rem;bottom:1rem;z-index:9999;font-family:inherit";

        var menu = document.createElement("div");
        menu.style.cssText = "display:none;margin-bottom:.5rem;padding:.4rem;background:#202020;border:1px solid rgba(255,255,255,.18);border-radius:.6rem;box-shadow:0 8px 28px rgba(0,0,0,.45)";
        users.forEach(function (user) {
            var item = document.createElement("button");
            item.type = "button";
            item.textContent = (user.Id === currentId ? "✓ " : "") + user.Name;
            item.style.cssText = "display:block;width:100%;padding:.65rem .9rem;border:0;border-radius:.4rem;background:transparent;color:#fff;text-align:left;font-size:1rem;cursor:pointer";
            item.onmouseenter = function () { item.style.background = "rgba(255,255,255,.12)"; };
            item.onmouseleave = function () { item.style.background = "transparent"; };
            item.onclick = function () {
                if (user.Id !== currentId) {
                    switchProfile(user);
                } else {
                    menu.style.display = "none";
                }
            };
            menu.appendChild(item);
        });

        var button = document.createElement("button");
        button.type = "button";
        button.textContent = current ? current.Name + " ▾" : "Profiles ▾";
        button.setAttribute("aria-label", "Switch profile");
        button.style.cssText = "padding:.65rem 1rem;border:1px solid rgba(255,255,255,.22);border-radius:999px;background:#202020;color:#fff;box-shadow:0 8px 28px rgba(0,0,0,.45);font-size:1rem;cursor:pointer";
        button.onclick = function () {
            menu.style.display = menu.style.display === "none" ? "block" : "none";
        };

        root.appendChild(menu);
        root.appendChild(button);
        document.body.appendChild(root);
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();
