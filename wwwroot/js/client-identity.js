(function () {
    'use strict';

    const STORAGE_KEY = 'sap_hub_client_id';
    const COOKIE_NAME = 'sap_hub_client_id';
    const SYNC_FLAG_KEY = 'sap_hub_id_reloaded';
    const COOKIE_MAX_AGE_SECONDS = 365 * 24 * 60 * 60;
    const VALID_ID_PATTERN = /^[A-Za-z0-9_-]{32,128}$/;

    function isValidId(value) {
        return typeof value === 'string' && VALID_ID_PATTERN.test(value.trim());
    }

    function readCookie(name) {
        const prefix = name + '=';
        const parts = document.cookie ? document.cookie.split(';') : [];
        for (let i = 0; i < parts.length; i++) {
            const item = parts[i].trim();
            if (item.startsWith(prefix)) {
                return decodeURIComponent(item.substring(prefix.length));
            }
        }
        return null;
    }

    function writeCookie(name, value) {
        const secureAttr = window.location.protocol === 'https:' ? '; Secure' : '';
        document.cookie =
            name + '=' + encodeURIComponent(value) +
            '; Path=/; Max-Age=' + COOKIE_MAX_AGE_SECONDS +
            '; SameSite=Lax' + secureAttr;
    }

    function readLocalStorage(key) {
        try {
            return window.localStorage.getItem(key);
        } catch {
            return null;
        }
    }

    function writeLocalStorage(key, value) {
        try {
            window.localStorage.setItem(key, value);
        } catch {
            // 瀏覽器隱私模式或停用 localStorage 時降級僅依賴 Cookie
        }
    }

    function generateHighEntropyId() {
        if (window.crypto && typeof window.crypto.getRandomValues === 'function') {
            const bytes = new Uint8Array(32); // 256-bit 隨機性（NFR07）
            window.crypto.getRandomValues(bytes);
            return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
        }

        // 極少見舊環境備援
        let fallback = '';
        while (fallback.length < 64) {
            fallback += Math.random().toString(16).slice(2);
        }
        return fallback.slice(0, 64);
    }

    function initializeIdentity() {
        const storedId = readLocalStorage(STORAGE_KEY);
        const cookieId = readCookie(COOKIE_NAME);
        const hasValidStored = isValidId(storedId);
        const hasValidCookie = isValidId(cookieId);

        let activeId;

        if (hasValidStored) {
            activeId = storedId.trim();
            if (!hasValidCookie || cookieId.trim() !== activeId) {
                writeCookie(COOKIE_NAME, activeId);
                // 若使用者曾清除 Cookie 但 localStorage 仍保留識別碼，重載一次讓伺服器端帶出歷史紀錄（AC12）
                try {
                    if (!window.sessionStorage.getItem(SYNC_FLAG_KEY)) {
                        window.sessionStorage.setItem(SYNC_FLAG_KEY, '1');
                        window.location.reload();
                        return activeId;
                    }
                } catch {
                    // 忽略 sessionStorage 存取錯誤
                }
            } else {
                try {
                    window.sessionStorage.removeItem(SYNC_FLAG_KEY);
                } catch {
                    // ignore
                }
            }
        } else if (hasValidCookie) {
            activeId = cookieId.trim();
            writeLocalStorage(STORAGE_KEY, activeId);
        } else {
            activeId = generateHighEntropyId();
            writeLocalStorage(STORAGE_KEY, activeId);
            writeCookie(COOKIE_NAME, activeId);
        }

        return activeId;
    }

    const resolvedClientId = initializeIdentity();

    window.SapHubIdentity = {
        headerName: 'X-Client-Id',
        getClientId: function () {
            const latest = readLocalStorage(STORAGE_KEY);
            if (isValidId(latest)) {
                return latest.trim();
            }
            return resolvedClientId;
        },
        ensureSynced: function () {
            const id = this.getClientId();
            if (isValidId(id)) {
                writeLocalStorage(STORAGE_KEY, id);
                writeCookie(COOKIE_NAME, id);
            }
            return id;
        }
    };
})();
