(function () {
    'use strict';

    document.addEventListener('DOMContentLoaded', function () {
        // 手機版導覽列切換
        const mobileMenuBtn = document.getElementById('mobileMenuBtn');
        const mobileMenu = document.getElementById('mobileMenu');
        if (mobileMenuBtn && mobileMenu) {
            mobileMenuBtn.addEventListener('click', function () {
                const isHidden = mobileMenu.classList.toggle('hidden');
                mobileMenuBtn.setAttribute('aria-expanded', String(!isHidden));
            });
        }

        // 可關閉提示訊息（data-dismiss-alert）
        document.querySelectorAll('[data-dismiss-alert]').forEach(function (btn) {
            btn.addEventListener('click', function () {
                const alertEl = btn.closest('[role="alert"]');
                if (alertEl) {
                    alertEl.remove();
                }
            });
        });

        // 原生 dialog 開關綁定（data-open-dialog / data-close-dialog）
        document.querySelectorAll('[data-open-dialog]').forEach(function (trigger) {
            trigger.addEventListener('click', function () {
                const dialogId = trigger.getAttribute('data-open-dialog');
                const dialog = dialogId ? document.getElementById(dialogId) : null;
                if (dialog && typeof dialog.showModal === 'function') {
                    dialog.showModal();
                }
            });
        });

        document.querySelectorAll('[data-close-dialog]').forEach(function (closer) {
            closer.addEventListener('click', function () {
                const dialog = closer.closest('dialog');
                if (dialog && typeof dialog.close === 'function') {
                    dialog.close();
                }
            });
        });

        // 表單送出前確保匿名識別碼已同步至 Cookie 與隱藏欄位
        document.querySelectorAll('form[data-sync-client-id]').forEach(function (form) {
            form.addEventListener('submit', function () {
                if (window.SapHubIdentity && typeof window.SapHubIdentity.ensureSynced === 'function') {
                    const clientId = window.SapHubIdentity.ensureSynced();
                    let hidden = form.querySelector('input[name="clientId"]');
                    if (!hidden) {
                        hidden = document.createElement('input');
                        hidden.type = 'hidden';
                        hidden.name = 'clientId';
                        form.appendChild(hidden);
                    }
                    hidden.value = clientId || '';
                }
            });
        });
    });
})();
