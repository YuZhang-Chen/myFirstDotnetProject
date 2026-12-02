(function () {
    'use strict';

    const BASE_BADGE_CLASS = 'inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-medium';

    function buildHeaders() {
        const headers = { 'Accept': 'application/json' };
        if (window.SapHubIdentity && typeof window.SapHubIdentity.getClientId === 'function') {
            const clientId = window.SapHubIdentity.getClientId();
            if (clientId) {
                headers[window.SapHubIdentity.headerName || 'X-Client-Id'] = clientId;
            }
        }
        return headers;
    }

    function formatElapsed(createdAtIso) {
        if (!createdAtIso) return '';
        const createdMs = Date.parse(createdAtIso);
        if (Number.isNaN(createdMs)) return '';
        const diffSec = Math.max(0, Math.floor((Date.now() - createdMs) / 1000));
        const mins = Math.floor(diffSec / 60);
        const secs = diffSec % 60;
        return mins > 0 ? `${mins} 分 ${secs} 秒` : `${secs} 秒`;
    }

    function updateStepper(stepperEl, stageNumber, status) {
        if (!stepperEl) return;
        const items = stepperEl.querySelectorAll('[data-step-index]');
        const isFailed = status === 'Failed';
        const isCompleted = status === 'Completed' || status === 'PartiallyCompleted';

        items.forEach(function (item) {
            const stepIndex = Number(item.getAttribute('data-step-index'));
            const dot = item.querySelector('.step-dot');
            item.classList.remove('step-completed', 'step-active', 'step-failed', 'step-pending');

            if (isCompleted || stepIndex < stageNumber) {
                item.classList.add('step-completed');
                if (dot) dot.textContent = '✓';
            } else if (stepIndex === stageNumber) {
                if (isFailed) {
                    item.classList.add('step-failed');
                    if (dot) dot.textContent = '✕';
                } else {
                    item.classList.add('step-active');
                    if (dot) dot.textContent = String(stepIndex);
                }
            } else {
                item.classList.add('step-pending');
                if (dot) dot.textContent = String(stepIndex);
            }
        });
    }

    function initDetailProgressPolling(config) {
        if (!config || !config.statusUrl) return;

        const statusBadge = document.getElementById('statusBadge');
        const stageDisplay = document.getElementById('stageDisplay');
        const progressPercent = document.getElementById('progressPercent');
        const progressBar = document.getElementById('progressBar');
        const progressContainer = document.getElementById('progressContainer');
        const sourceCountHint = document.getElementById('liveSourceCount');
        const elapsedHint = document.getElementById('liveElapsedTime');
        const pollingHint = document.getElementById('pollingHint');
        const stepperEl = document.getElementById('researchStepper');

        let consecutiveFailures = 0;
        let timerId = null;

        if (elapsedHint && config.createdAtIso) {
            const updateTimerText = function () {
                elapsedHint.textContent = formatElapsed(config.createdAtIso);
            };
            updateTimerText();
            window.setInterval(updateTimerText, 1000);
        }

        function scheduleNext() {
            const baseDelay = document.hidden ? 6000 : 2000;
            const backoff = consecutiveFailures > 0
                ? Math.min(10000, baseDelay * Math.pow(1.5, consecutiveFailures))
                : baseDelay;
            timerId = window.setTimeout(poll, backoff);
        }

        async function poll() {
            try {
                const response = await fetch(config.statusUrl, {
                    cache: 'no-store',
                    headers: buildHeaders()
                });

                if (!response.ok) {
                    consecutiveFailures++;
                    if (pollingHint) {
                        pollingHint.textContent = '暫時無法取得最新進度，正在自動重試連線...';
                    }
                    scheduleNext();
                    return;
                }

                consecutiveFailures = 0;
                const data = await response.json();

                if (statusBadge) {
                    statusBadge.textContent = data.statusDisplay;
                    statusBadge.className = `${BASE_BADGE_CLASS} ${data.statusBadgeClass}`;
                }
                if (stageDisplay) {
                    stageDisplay.textContent = data.stageDisplay;
                }
                if (progressPercent) {
                    progressPercent.textContent = String(data.progressPercentage);
                }
                if (progressBar) {
                    progressBar.style.width = `${data.progressPercentage}%`;
                }
                if (progressContainer) {
                    progressContainer.setAttribute('aria-valuenow', String(data.progressPercentage));
                }
                if (sourceCountHint && typeof data.sourceCount === 'number') {
                    sourceCountHint.textContent = String(data.sourceCount);
                }
                if (pollingHint) {
                    pollingHint.textContent = 'Multi-Agent 正在背景執行研究任務，頁面會自動更新進度並於完成後載入報告...';
                }

                updateStepper(stepperEl, Number(data.stageNumber || 0), data.status);

                if (data.isTerminal) {
                    window.location.reload();
                    return;
                }
            } catch {
                consecutiveFailures++;
                if (pollingHint) {
                    pollingHint.textContent = '網路連線暫時中斷，系統將自動重試更新進度...';
                }
            }

            scheduleNext();
        }

        document.addEventListener('visibilitychange', function () {
            if (!document.hidden && timerId !== null) {
                window.clearTimeout(timerId);
                timerId = null;
                poll();
            }
        });

        timerId = window.setTimeout(poll, 1200);
    }

    function initListProgressPolling(config) {
        if (!config || !config.batchStatusUrl) return;

        function getActiveElements() {
            return Array.from(document.querySelectorAll('[data-polling-session-id]'))
                .filter(function (el) {
                    return el.getAttribute('data-polling-active') === 'true';
                });
        }

        if (getActiveElements().length === 0) return;

        let consecutiveFailures = 0;
        let timerId = null;

        function scheduleNext() {
            if (getActiveElements().length === 0) return;
            const baseDelay = document.hidden ? 8000 : 3000;
            const backoff = consecutiveFailures > 0
                ? Math.min(12000, baseDelay * Math.pow(1.5, consecutiveFailures))
                : baseDelay;
            timerId = window.setTimeout(pollBatch, backoff);
        }

        async function pollBatch() {
            const activeEls = getActiveElements();
            if (activeEls.length === 0) return;

            const ids = activeEls
                .map(function (el) { return el.getAttribute('data-polling-session-id'); })
                .filter(Boolean);

            if (ids.length === 0) return;

            try {
                const separator = config.batchStatusUrl.includes('?') ? '&' : '?';
                const url = `${config.batchStatusUrl}${separator}ids=${encodeURIComponent(ids.join(','))}`;
                const response = await fetch(url, {
                    cache: 'no-store',
                    headers: buildHeaders()
                });

                if (!response.ok) {
                    consecutiveFailures++;
                    scheduleNext();
                    return;
                }

                consecutiveFailures = 0;
                const statuses = await response.json();
                const statusMap = new Map();
                if (Array.isArray(statuses)) {
                    statuses.forEach(function (item) {
                        statusMap.set(String(item.id), item);
                    });
                }

                activeEls.forEach(function (el) {
                    const id = el.getAttribute('data-polling-session-id');
                    const data = statusMap.get(id);
                    if (!data) return;

                    const badge = el.querySelector('[data-role="status-badge"]');
                    if (badge) {
                        badge.textContent = data.statusDisplay;
                        badge.className = `${BASE_BADGE_CLASS} ${data.statusBadgeClass}`;
                    }

                    const stageEl = el.querySelector('[data-role="stage-display"]');
                    if (stageEl) {
                        stageEl.textContent = data.stageDisplay;
                    }

                    const barEl = el.querySelector('[data-role="progress-bar"]');
                    if (barEl) {
                        barEl.style.width = `${data.progressPercentage}%`;
                        if (data.isTerminal) {
                            barEl.classList.remove('progress-bar-animated');
                        }
                    }

                    const percentEl = el.querySelector('[data-role="progress-percent"]');
                    if (percentEl) {
                        percentEl.textContent = `${data.progressPercentage}%`;
                    }

                    const sourceCountEl = el.querySelector('[data-role="source-count"]');
                    if (sourceCountEl && typeof data.sourceCount === 'number') {
                        sourceCountEl.textContent = String(data.sourceCount);
                    }

                    const hasReportEl = el.querySelector('[data-role="has-report-badge"]');
                    if (hasReportEl && data.hasReport) {
                        hasReportEl.classList.remove('hidden');
                    }

                    const pdfBtn = el.querySelector('[data-role="pdf-export-link"]');
                    if (pdfBtn && data.hasReport) {
                        pdfBtn.classList.remove('hidden');
                    }

                    if (data.isTerminal) {
                        el.setAttribute('data-polling-active', 'false');
                    }
                });
            } catch {
                consecutiveFailures++;
            }

            scheduleNext();
        }

        document.addEventListener('visibilitychange', function () {
            if (!document.hidden && timerId !== null) {
                window.clearTimeout(timerId);
                timerId = null;
                pollBatch();
            }
        });

        timerId = window.setTimeout(pollBatch, 2000);
    }

    window.SapHubProgress = {
        initDetailProgressPolling: initDetailProgressPolling,
        initListProgressPolling: initListProgressPolling
    };
})();
