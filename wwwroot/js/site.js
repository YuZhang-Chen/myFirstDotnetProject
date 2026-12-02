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

        // 系統健康狀態 Dialog（取代另開分頁檢視 /health）
        const healthDialog = document.getElementById('healthCheckDialog');
        const healthRefreshBtn = document.getElementById('healthRefreshBtn');
        const healthLoadingState = document.getElementById('healthLoadingState');
        const healthErrorState = document.getElementById('healthErrorState');
        const healthErrorMessage = document.getElementById('healthErrorMessage');
        const healthContentState = document.getElementById('healthContentState');
        const healthOverallCard = document.getElementById('healthOverallCard');
        const healthOverallDot = document.getElementById('healthOverallDot');
        const healthOverallBadge = document.getElementById('healthOverallBadge');
        const healthTimestamp = document.getElementById('healthTimestamp');
        const healthChecksList = document.getElementById('healthChecksList');
        const healthRawJson = document.getElementById('healthRawJson');

        function getHealthStatusStyle(status) {
            switch (status) {
                case 'Healthy':
                    return {
                        label: '正常（Healthy）',
                        card: 'border-emerald-200 bg-emerald-50/70',
                        dot: 'bg-emerald-500',
                        badge: 'bg-emerald-100 text-emerald-800'
                    };
                case 'Degraded':
                    return {
                        label: '降級（Degraded）',
                        card: 'border-amber-200 bg-amber-50/70',
                        dot: 'bg-amber-500',
                        badge: 'bg-amber-100 text-amber-800'
                    };
                default:
                    return {
                        label: status ? '異常（' + status + '）' : '異常（Unhealthy）',
                        card: 'border-rose-200 bg-rose-50/70',
                        dot: 'bg-rose-500',
                        badge: 'bg-rose-100 text-rose-800'
                    };
            }
        }

        function getCheckDisplayName(name) {
            if (name === 'postgresql') return 'PostgreSQL 資料庫';
            if (name === 'llm') return 'LLM 服務設定';
            return name || '未知項目';
        }

        async function loadHealthStatus() {
            if (!healthDialog) return;

            healthLoadingState.classList.remove('hidden');
            healthErrorState.classList.add('hidden');
            healthContentState.classList.add('hidden');
            if (healthRefreshBtn) {
                healthRefreshBtn.disabled = true;
                healthRefreshBtn.classList.add('opacity-60', 'cursor-not-allowed');
            }

            try {
                const response = await fetch('/health', {
                    headers: { 'Accept': 'application/json' },
                    cache: 'no-store'
                });

                const rawText = await response.text();
                let data;
                try {
                    data = JSON.parse(rawText);
                } catch {
                    throw new Error('伺服器回應格式非預期（HTTP ' + response.status + '）。');
                }

                const overallStyle = getHealthStatusStyle(data.status);
                healthOverallCard.className = 'flex items-center justify-between rounded-xl border px-4 py-3 ' + overallStyle.card;
                healthOverallDot.className = 'inline-block w-2.5 h-2.5 rounded-full ' + overallStyle.dot;
                healthOverallBadge.className = 'inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-semibold ' + overallStyle.badge;
                healthOverallBadge.textContent = overallStyle.label;

                if (data.timestamp) {
                    const parsedTime = new Date(data.timestamp);
                    healthTimestamp.textContent = isNaN(parsedTime.getTime())
                        ? String(data.timestamp)
                        : '檢查時間：' + parsedTime.toLocaleString('zh-TW', { hour12: false });
                } else {
                    healthTimestamp.textContent = '';
                }

                healthChecksList.innerHTML = '';
                const checks = Array.isArray(data.checks) ? data.checks : [];
                checks.forEach(function (item) {
                    const itemStyle = getHealthStatusStyle(item.status);
                    const row = document.createElement('div');
                    row.className = 'rounded-xl border border-slate-200 bg-white px-4 py-3';

                    const top = document.createElement('div');
                    top.className = 'flex items-center justify-between gap-2';

                    const titleWrap = document.createElement('div');
                    titleWrap.className = 'flex items-center gap-2';

                    const title = document.createElement('span');
                    title.className = 'text-sm font-semibold text-slate-800';
                    title.textContent = getCheckDisplayName(item.name);

                    const keyTag = document.createElement('code');
                    keyTag.className = 'text-[11px] px-1.5 py-0.5 rounded bg-slate-100 text-slate-500 font-mono';
                    keyTag.textContent = item.name || '';

                    titleWrap.appendChild(title);
                    if (item.name) titleWrap.appendChild(keyTag);

                    const rightWrap = document.createElement('div');
                    rightWrap.className = 'flex items-center gap-2 shrink-0';

                    if (typeof item.durationMs === 'number') {
                        const duration = document.createElement('span');
                        duration.className = 'text-xs text-slate-400 font-mono';
                        duration.textContent = item.durationMs.toFixed(2) + ' ms';
                        rightWrap.appendChild(duration);
                    }

                    const badge = document.createElement('span');
                    badge.className = 'inline-flex items-center px-2 py-0.5 rounded-full text-xs font-semibold ' + itemStyle.badge;
                    badge.textContent = item.status || 'Unknown';
                    rightWrap.appendChild(badge);

                    top.appendChild(titleWrap);
                    top.appendChild(rightWrap);
                    row.appendChild(top);

                    if (item.description) {
                        const desc = document.createElement('p');
                        desc.className = 'text-xs text-slate-500 mt-1.5 leading-relaxed';
                        desc.textContent = item.description;
                        row.appendChild(desc);
                    }

                    healthChecksList.appendChild(row);
                });

                healthRawJson.textContent = JSON.stringify(data, null, 2);

                healthLoadingState.classList.add('hidden');
                healthContentState.classList.remove('hidden');
            } catch (err) {
                healthLoadingState.classList.add('hidden');
                healthErrorState.classList.remove('hidden');
                healthErrorMessage.textContent = err && err.message ? err.message : '連線至 /health 時發生未知錯誤。';
            } finally {
                if (healthRefreshBtn) {
                    healthRefreshBtn.disabled = false;
                    healthRefreshBtn.classList.remove('opacity-60', 'cursor-not-allowed');
                }
            }
        }

        if (healthDialog) {
            document.querySelectorAll('[data-open-health-dialog]').forEach(function (trigger) {
                trigger.addEventListener('click', function () {
                    if (mobileMenu && !mobileMenu.classList.contains('hidden')) {
                        mobileMenu.classList.add('hidden');
                        if (mobileMenuBtn) {
                            mobileMenuBtn.setAttribute('aria-expanded', 'false');
                        }
                    }
                    if (typeof healthDialog.showModal === 'function') {
                        healthDialog.showModal();
                    }
                    loadHealthStatus();
                });
            });

            // 點擊遮罩背景時關閉 Dialog
            healthDialog.addEventListener('click', function (e) {
                if (e.target === healthDialog) {
                    healthDialog.close();
                }
            });

            if (healthRefreshBtn) {
                healthRefreshBtn.addEventListener('click', loadHealthStatus);
            }
        }
    });
})();
