(function () {
    var page = document.querySelector('.chat-page');
    if (!page) return;

    // ================= main tabs (no page reload) =================
    var tabsEl = document.getElementById('main-tabs');
    var views = {
        overview: document.getElementById('view-overview'),
        rooms: document.getElementById('view-rooms')
    };
    var currentTab = tabsEl ? tabsEl.getAttribute('data-current') || 'overview' : 'overview';

    function showTab(name) {
        if (!views[name]) return;
        currentTab = name;

        Object.keys(views).forEach(function (key) {
            if (views[key]) views[key].hidden = key !== name;
        });

        tabsEl.querySelectorAll('.chat-tab').forEach(function (btn) {
            btn.classList.toggle('active', btn.getAttribute('data-tab') === name);
        });

        if (name === 'overview') ensureChart();
    }

    if (tabsEl) {
        tabsEl.addEventListener('click', function (e) {
            var btn = e.target.closest('.chat-tab');
            if (btn) showTab(btn.getAttribute('data-tab'));
        });
    }

    // Links such as the period buttons and Refresh keep the open tab.
    document.querySelectorAll('a[data-keep-tab]').forEach(function (a) {
        a.addEventListener('click', function (e) {
            e.preventDefault();
            var url = new URL(a.href, window.location.href);
            url.searchParams.set('tab', currentTab);
            window.location.href = url.toString();
        });
    });

    // ================= auto-submit the sort dropdown =================
    document.querySelectorAll('select[data-autosubmit]').forEach(function (sel) {
        sel.addEventListener('change', function () { sel.form.submit(); });
    });

    // ================= click an ID to copy it =================
    function toast(text) {
        var old = document.querySelector('.chat-toast');
        if (old) old.remove();

        var el = document.createElement('div');
        el.className = 'chat-toast';
        el.textContent = text;
        document.body.appendChild(el);
        setTimeout(function () { el.remove(); }, 1600);
    }

    function copyText(text) {
        if (navigator.clipboard && window.isSecureContext) {
            return navigator.clipboard.writeText(text);
        }
        return new Promise(function (resolve, reject) {
            var ta = document.createElement('textarea');
            ta.value = text;
            ta.style.position = 'fixed';
            ta.style.opacity = '0';
            document.body.appendChild(ta);
            ta.select();
            try { document.execCommand('copy') ? resolve() : reject(); }
            catch (err) { reject(err); }
            ta.remove();
        });
    }

    document.addEventListener('click', function (e) {
        var el = e.target.closest('[data-copy]');
        if (!el) return;
        copyText(el.getAttribute('data-copy'))
            .then(function () { toast('Chat room ID copied'); })
            .catch(function () { toast('Could not copy'); });
    });

    // ================= chart =================
    var dataEl = document.getElementById('analytics-data');
    var canvas = document.getElementById('chart-main');
    var totalEl = document.getElementById('chart-total');
    var kindEl = document.getElementById('chart-kind');
    var granEl = document.getElementById('chart-gran');

    var data = null;
    try { data = dataEl ? JSON.parse(dataEl.textContent) : null; } catch (e) { data = null; }

    var chart = null;
    var kind = 'messages';
    var gran = 'day';

    function currentSeries() {
        if (kind === 'created') return data.roomsCreated;
        if (kind === 'active') return data.activeRooms;
        if (gran === 'week') return data.messagesWeek;
        if (gran === 'month') return data.messagesMonth;
        return data.messagesDay;
    }

    function sum(values) {
        return values.reduce(function (a, b) { return a + b; }, 0);
    }

    function render() {
        if (!canvas || !data) return;

        if (typeof Chart === 'undefined') {
            canvas.parentNode.innerHTML =
                '<p class="chat-empty">The chart library could not be loaded. Check the internet connection.</p>';
            return;
        }

        var s = currentSeries();
        var type = kind === 'active' ? 'line' : 'bar';
        var purple = '#7c3aed';
        var label = kind === 'messages' ? 'Messages'
                  : kind === 'created' ? 'Chat rooms created'
                  : 'Active chat rooms';

        if (chart) chart.destroy();

        chart = new Chart(canvas, {
            type: type,
            data: {
                labels: s.labels,
                datasets: [{
                    label: label,
                    data: s.values,
                    backgroundColor: type === 'line' ? 'rgba(124, 58, 237, 0.18)' : purple,
                    borderColor: purple,
                    borderWidth: type === 'line' ? 2 : 0,
                    borderRadius: type === 'bar' ? 6 : 0,
                    fill: type === 'line',
                    tension: 0.3,
                    pointRadius: 3
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: { legend: { display: false } },
                scales: {
                    x: { grid: { display: false }, ticks: { maxRotation: 0, autoSkip: true } },
                    y: { beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        if (totalEl) {
            if (kind === 'active') {
                totalEl.textContent = 'Busiest point: ' + Math.max.apply(null, s.values.concat([0])) + ' rooms with messages';
            } else if (kind === 'created') {
                totalEl.textContent = 'Total in chart: ' + sum(s.values) + ' rooms created';
            } else {
                totalEl.textContent = 'Total in chart: ' + sum(s.values) + ' messages';
            }
        }
    }

    function ensureChart() {
        if (!chart) {
            render();
        } else {
            chart.resize();
        }
    }

    if (kindEl) {
        kindEl.addEventListener('click', function (e) {
            var btn = e.target.closest('button[data-kind]');
            if (!btn) return;

            kind = btn.getAttribute('data-kind');
            kindEl.querySelectorAll('button').forEach(function (b) {
                b.classList.toggle('active', b === btn);
            });

            // Daily / Weekly / Monthly only applies to the Messages chart.
            if (granEl) granEl.hidden = kind !== 'messages';

            render();
        });
    }

    if (granEl) {
        granEl.addEventListener('click', function (e) {
            var btn = e.target.closest('button[data-gran]');
            if (!btn) return;

            gran = btn.getAttribute('data-gran');
            granEl.querySelectorAll('button').forEach(function (b) {
                b.classList.toggle('active', b === btn);
            });

            render();
        });
    }

    // Draw the chart now if the Overview tab is the one showing.
    if (currentTab === 'overview') ensureChart();
})();