mergeInto(LibraryManager.library, {
    Orcos4_GetQueryRoomCode: function () {
        var code = "";
        try {
            if (typeof window !== "undefined" && window.location && window.location.search) {
                var params = new URLSearchParams(window.location.search);
                var raw = params.get("room") || params.get("sala") || "";
                code = raw.trim().toUpperCase().replace(/[^A-Z0-9]/g, "").slice(0, 8);
            }
        } catch (e) {
            code = "";
        }

        var bufferSize = lengthBytesUTF8(code) + 1;
        var buffer = _malloc(bufferSize);
        stringToUTF8(code, buffer, bufferSize);
        return buffer;
    },

    Orcos4_CopyInviteUrl: function (urlPtr) {
        try {
            var url = UTF8ToString(urlPtr);
            if (!url) return;

            if (typeof window !== "undefined" && window.Orcos4Coop && typeof window.Orcos4Coop.copyInviteUrl === "function") {
                window.Orcos4Coop.copyInviteUrl(url);
                return;
            }

            if (typeof navigator !== "undefined" && navigator.clipboard && typeof navigator.clipboard.writeText === "function") {
                navigator.clipboard.writeText(url).catch(function () {});
            } else if (typeof document !== "undefined") {
                var ta = document.createElement("textarea");
                ta.value = url;
                ta.setAttribute("readonly", "");
                ta.style.position = "fixed";
                ta.style.opacity = "0";
                document.body.appendChild(ta);
                ta.select();
                try { document.execCommand("copy"); } catch (e) {}
                document.body.removeChild(ta);
            }
        } catch (e) {}
    },

    Orcos4_WebRtcJoin: function (roomCodePtr, playerIdPtr, isHost, apiUrlPtr) {
        try {
            var roomCode = UTF8ToString(roomCodePtr);
            var playerId = UTF8ToString(playerIdPtr);
            var apiUrl = UTF8ToString(apiUrlPtr);
            if (typeof window !== "undefined" && window.Orcos4Coop && typeof window.Orcos4Coop.join === "function") {
                window.Orcos4Coop.join(roomCode, playerId, !!isHost, apiUrl);
            }
        } catch (e) {}
    },

    Orcos4_WebRtcSend: function (jsonPtr) {
        try {
            var json = UTF8ToString(jsonPtr);
            if (!json) return;
            if (typeof window !== "undefined" && window.Orcos4Coop && typeof window.Orcos4Coop.broadcast === "function") {
                window.Orcos4Coop.broadcast(json);
            }
        } catch (e) {}
    },

    Orcos4_WebRtcSignal: function (senderIdPtr, signalJsonPtr) {
        try {
            var senderId = UTF8ToString(senderIdPtr);
            var signalJson = UTF8ToString(signalJsonPtr);
            if (typeof window !== "undefined" && window.Orcos4Coop && typeof window.Orcos4Coop.handleRemoteSignal === "function") {
                window.Orcos4Coop.handleRemoteSignal(senderId, signalJson);
            }
        } catch (e) {}
    },

    Orcos4_WebRtcSyncPeers: function (peerIdsCsvPtr) {
        try {
            var csv = UTF8ToString(peerIdsCsvPtr);
            if (typeof window !== "undefined" && window.Orcos4Coop && typeof window.Orcos4Coop.syncPeers === "function") {
                window.Orcos4Coop.syncPeers(csv);
            }
        } catch (e) {}
    },

    Orcos4_WebRtcLeave: function () {
        try {
            if (typeof window !== "undefined" && window.Orcos4Coop && typeof window.Orcos4Coop.leave === "function") {
                window.Orcos4Coop.leave();
            }
        } catch (e) {}
    },

    Orcos4_PromptText: function (titlePtr, currentPtr) {
        var result = null;
        try {
            if (document.exitPointerLock && document.pointerLockElement) document.exitPointerLock();
            result = window.prompt(UTF8ToString(titlePtr), UTF8ToString(currentPtr));
        } catch (e) { result = null; }
        if (result === null || result === undefined) return null;
        var size = lengthBytesUTF8(result) + 1;
        var buffer = _malloc(size);
        stringToUTF8(result, buffer, size);
        return buffer;
    },

    Orcos4_SetLobbyVisible: function (isOpen) {
        try {
            if (typeof window !== "undefined" && typeof window.Orcos4SetLobbyVisible === "function") {
                window.Orcos4SetLobbyVisible(!!isOpen);
            }
        } catch (e) {}
    }
});
