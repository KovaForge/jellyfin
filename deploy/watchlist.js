(function () {
    "use strict";

    var BOARD_ID = "kovaforge-watchlist";
    var BUTTON_ID = "kovaforge-watchlist-button";
    var ORDER = { ReadyToWatch: 0, SomeSeasonsAvailable: 1, NotInLibrary: 2 };
    var LABELS = {
        ReadyToWatch: "Ready to watch",
        SomeSeasonsAvailable: "Some seasons available",
        NotInLibrary: "Not in library"
    };
    var FILTERS = [["All", null], ["Movies", "Movie"], ["TV", "Series"]];

    var filter = null;
    var watchlist = null;
    var watchlistUser = null;
    var pending = null;
    var pendingUser = null;
    var lastPlace = null;

    function session() {
        var servers;
        try {
            servers = JSON.parse(localStorage.getItem("jellyfin_credentials") || "{}").Servers || [];
        } catch (_) {
            servers = [];
        }
        return servers.find(function (server) { return server.AccessToken && server.UserId; });
    }

    async function api(path, method) {
        var response = await fetch(new URL("../" + path, window.location.href), {
            method: method || "GET",
            headers: { "Authorization": "MediaBrowser Token=\"" + session().AccessToken + "\"" }
        });
        if (!response.ok) {
            throw new Error(path.split("?")[0] + " returned " + response.status);
        }
        return response.status === 204 ? null : response.json();
    }

    function load(force) {
        var current = session();
        if (!current) {
            return Promise.reject(new Error("Not signed in"));
        }
        if (!force && watchlist && watchlistUser === current.UserId) {
            return Promise.resolve(watchlist);
        }
        if (!pending || pendingUser !== current.UserId) {
            var request = api("Watchlist").then(function (result) {
                // A profile switch while loading must not show the previous profile's list.
                if (pending === request) {
                    watchlist = result;
                    watchlistUser = current.UserId;
                }
                return result;
            }).finally(function () {
                if (pending === request) {
                    pending = null;
                }
            });
            pending = request;
            pendingUser = current.UserId;
        }
        return pending;
    }

    function element(tag, className, text) {
        var node = document.createElement(tag);
        node.className = className || "";
        if (text) {
            node.textContent = text;
        }
        return node;
    }

    function route() {
        var parts = window.location.hash.replace(/^#!?\/?/, "").split("?");
        return { name: parts[0].replace(/\.html$/, ""), query: new URLSearchParams(parts[1] || "") };
    }

    function detailsUrl(itemId) {
        return "#/details?id=" + itemId + "&serverId=" + session().Id;
    }

    async function play(item) {
        try {
            var itemId = item.ItemId;
            if (item.Type === "Series") {
                var next = await api("Shows/NextUp?limit=1&enableResumable=true&seriesId=" + itemId + "&userId=" + session().UserId);
                if (next.Items.length) {
                    itemId = next.Items[0].Id;
                }
            }
            var deviceId = localStorage.getItem("_deviceId2");
            var sessions = deviceId ? await api("Sessions?deviceId=" + encodeURIComponent(deviceId)) : [];
            var own = sessions.find(function (candidate) {
                return candidate.UserId === session().UserId && candidate.SupportsRemoteControl;
            });
            if (own) {
                await api("Sessions/" + own.Id + "/Playing?playCommand=PlayNow&itemIds=" + itemId, "POST");
                return;
            }
        } catch (error) {
            console.warn("Watchlist: could not start playback directly", error);
        }
        window.location.hash = detailsUrl(item.ItemId);
    }

    function seasonText(item) {
        if (!item.SeasonsInLibrary && !item.SeasonsAired) {
            return "";
        }
        return item.SeasonsAired
            ? item.SeasonsInLibrary + " of " + item.SeasonsAired + (item.SeasonsAired === 1 ? " season" : " seasons")
            : item.SeasonsInLibrary + (item.SeasonsInLibrary === 1 ? " season" : " seasons");
    }

    function card(item) {
        var node = element("div", "kf-wl-card");
        var poster = element(item.ItemId ? "a" : "div", "kf-wl-poster");
        if (item.ItemId) {
            poster.href = detailsUrl(item.ItemId);
            poster.setAttribute("aria-label", item.Name);
        }
        poster.appendChild(element("span", "kf-wl-fallback", item.Name));

        var source = item.ItemId
            ? new URL("../Items/" + item.ItemId + "/Images/Primary?fillWidth=320&quality=90", window.location.href).href
            : item.PosterUrl;
        if (source) {
            var image = element("img");
            image.alt = "";
            image.loading = "lazy";
            image.referrerPolicy = "no-referrer";
            image.onerror = function () { image.remove(); };
            image.src = source;
            poster.appendChild(image);
        }
        poster.appendChild(element("span", "kf-wl-badge kf-wl-" + item.Availability, LABELS[item.Availability]));
        node.appendChild(poster);

        node.appendChild(element("div", "kf-wl-title", item.Name));
        var details = [item.Type === "Series" ? "TV" : "Movie", item.ProductionYear, seasonText(item)];
        node.appendChild(element("div", "kf-wl-meta", details.filter(Boolean).join(" · ")));

        var actions = element("div", "kf-wl-actions");
        if (item.CanPlay) {
            var playButton = element("button", "kf-wl-play", "Play");
            playButton.type = "button";
            playButton.setAttribute("aria-label", "Play " + item.Name);
            playButton.onclick = function () { play(item); };
            actions.appendChild(playButton);
        }
        if (!item.Source) {
            var removeButton = element("button", "", "Remove");
            removeButton.type = "button";
            removeButton.setAttribute("aria-label", "Remove " + item.Name + " from Watchlist");
            removeButton.onclick = async function () {
                removeButton.disabled = true;
                try {
                    await api("Watchlist/Items/" + item.Id, "DELETE");
                    await load(true);
                    update();
                } catch (error) {
                    console.warn("Watchlist: could not remove", error);
                    removeButton.disabled = false;
                }
            };
            actions.appendChild(removeButton);
        }
        node.appendChild(actions);
        return node;
    }

    function drawBoard(board) {
        var items = watchlist.Items.slice().sort(function (a, b) {
            return ORDER[a.Availability] - ORDER[b.Availability] || a.Name.localeCompare(b.Name);
        });
        var filters = element("div", "kf-wl-filters");
        filters.setAttribute("role", "group");
        filters.setAttribute("aria-label", "Filter Watchlist");
        FILTERS.forEach(function (entry) {
            var count = items.filter(function (item) { return !entry[1] || item.Type === entry[1]; }).length;
            var button = element("button", "", entry[0] + " " + count);
            button.type = "button";
            button.setAttribute("aria-pressed", String(filter === entry[1]));
            button.onclick = function () {
                filter = entry[1];
                drawBoard(board);
                board.querySelector("[aria-pressed=true]").focus();
            };
            filters.appendChild(button);
        });

        var shown = items.filter(function (item) { return !filter || item.Type === filter; });
        var grid = element("div", "kf-wl-grid");
        shown.forEach(function (item) { grid.appendChild(card(item)); });
        board.replaceChildren(filters, shown.length ? grid : element("p", "", "Nothing saved here yet."));
    }

    function removeBoard(board) {
        board.parentElement.classList.remove("kf-wl-active");
        board.remove();
    }

    // The board covers the standard list on the Watchlist view's own page, which keeps back, header and links working.
    function showBoard(current) {
        var existing = document.getElementById(BOARD_ID);
        var active = watchlist && current.name === "list" && current.query.get("parentId") === watchlist.ViewId;
        var page = active && document.querySelector(".page.libraryPage:not(.hide)");
        if (!page) {
            if (existing) {
                removeBoard(existing);
            }
            return;
        }
        if (existing && existing.parentElement === page && existing.kfData === watchlist) {
            // Adding a class that is already there still notifies the observer, which would loop forever.
            if (!page.classList.contains("kf-wl-active")) {
                page.classList.add("kf-wl-active");
            }
            return;
        }
        if (existing) {
            removeBoard(existing);
        }
        var board = element("div", "padded-left padded-right padded-bottom-page");
        board.id = BOARD_ID;
        board.kfData = watchlist;
        drawBoard(board);
        page.classList.add("kf-wl-active");
        page.appendChild(board);
    }

    function showButton(current) {
        var itemId = current.name === "details" ? current.query.get("id") : null;
        var existing = document.getElementById(BUTTON_ID);
        var container = itemId && document.querySelector(".page:not(.hide) .mainDetailButtons");
        if (existing && (!container || existing.parentElement !== container || existing.dataset.itemId !== itemId)) {
            existing.remove();
            existing = null;
        }
        if (!container || existing) {
            return;
        }

        var button = element("button", "button-flat detailButton emby-button");
        button.id = BUTTON_ID;
        button.type = "button";
        button.dataset.itemId = itemId;
        button.hidden = true;
        container.insertBefore(button, container.querySelector(".btnMoreCommands"));

        api("Items/" + itemId + "?userId=" + session().UserId).then(function (item) {
            if (item.Type === "Movie" || item.Type === "Series") {
                button.hidden = false;
                drawButton(button, itemId);
            }
        }).catch(function (error) { console.warn("Watchlist: could not read the item", error); });
    }

    function drawButton(button, itemId) {
        var entry = watchlist.Items.find(function (item) { return item.ItemId === itemId; });
        var external = entry && entry.Source;
        var label = external ? "On Watchlist, saved in Later" : entry ? "Remove from Watchlist" : "Add to Watchlist";
        var icon = element("span", "material-icons detailButton-icon " + (entry ? "bookmark" : "bookmark_border"));
        icon.setAttribute("aria-hidden", "true");
        var content = element("div", "detailButton-content");
        content.appendChild(icon);
        button.replaceChildren(content);
        button.title = label;
        button.setAttribute("aria-label", label);
        button.disabled = Boolean(external);
        button.onclick = async function () {
            button.disabled = true;
            try {
                await api("Watchlist/Items/" + (entry ? entry.Id : itemId), entry ? "DELETE" : "POST");
                await load(true);
            } catch (error) {
                console.warn("Watchlist: could not save", error);
            }
            drawButton(button, itemId);
        };
    }

    function update() {
        var current = session();
        if (!current || !watchlist || watchlistUser !== current.UserId) {
            // Nothing of the previous profile may stay on screen, even when the next list is slow or fails.
            var board = document.getElementById(BOARD_ID);
            var button = document.getElementById(BUTTON_ID);
            if (board) {
                removeBoard(board);
            }
            if (button) {
                button.remove();
            }
            return;
        }
        var place = route();
        showBoard(place);
        showButton(place);
    }

    // The web client navigates with pushState, which raises no event, so page changes are noticed here.
    function follow() {
        var current = session();
        var place = current && current.UserId + window.location.hash;
        if (!place || place === lastPlace) {
            update();
            return;
        }
        lastPlace = place;
        if (watchlistUser !== current.UserId) {
            update();
        }
        // Availability can change while the app stays open, so opening the page always asks again.
        load(route().name === "list").then(update).catch(function (error) { console.warn("Watchlist: could not load", error); });
    }

    function init() {
        var style = element("style");
        style.textContent = [
            ".kf-wl-active>:not(#" + BOARD_ID + "){display:none!important}",
            "#" + BOARD_ID + "{padding-top:1em}",
            "#" + BUTTON_ID + "{color:inherit}",
            ".kf-wl-filters{display:flex;gap:.5em;flex-wrap:wrap;margin:0 0 1.2em}",
            "#" + BOARD_ID + " button{font:inherit;color:inherit;cursor:pointer;border:1px solid rgba(128,128,128,.5);border-radius:.4em;background:rgba(128,128,128,.18);padding:.45em .9em;min-height:2.6em}",
            "#" + BOARD_ID + " button[aria-pressed=true],#" + BOARD_ID + " .kf-wl-play{background:#00739c;border-color:#00739c;color:#fff}",
            "#" + BOARD_ID + " button:focus-visible,#" + BOARD_ID + " a:focus-visible{outline:3px solid #00a4dc;outline-offset:2px}",
            ".kf-wl-grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(9.5em,1fr));gap:1.4em 1em}",
            ".kf-wl-card{min-width:0;display:flex;flex-direction:column}",
            ".kf-wl-poster{position:relative;display:flex;align-items:center;justify-content:center;aspect-ratio:2/3;border-radius:.4em;overflow:hidden;background:#26323a;color:#fff;text-decoration:none}",
            ".kf-wl-poster img{position:absolute;inset:0;width:100%;height:100%;object-fit:cover}",
            ".kf-wl-fallback{padding:.8em;text-align:center;font-weight:600;overflow-wrap:anywhere}",
            ".kf-wl-badge{position:absolute;left:0;right:0;bottom:0;padding:.4em .5em;font-size:.82em;font-weight:600;text-align:center;color:#fff}",
            ".kf-wl-ReadyToWatch{background:#17693a}.kf-wl-SomeSeasonsAvailable{background:#855000}.kf-wl-NotInLibrary{background:#454b50}",
            ".kf-wl-title{margin-top:.5em;font-weight:600;overflow-wrap:anywhere}",
            ".kf-wl-meta{font-size:.88em;opacity:.8;margin:.15em 0 .5em}",
            ".kf-wl-actions{display:flex;gap:.5em;flex-wrap:wrap;margin-top:auto}"
        ].join("");
        document.head.appendChild(style);

        new MutationObserver(follow).observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ["class"] });
        follow();
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();
