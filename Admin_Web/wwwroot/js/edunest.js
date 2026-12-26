(function () {
    'use strict';

    const STORAGE_KEY = 'edunest_admin_sidebar_collapsed';
    const app = document.getElementById('enApp');
    const toggleBtn = document.getElementById('sidebarToggle');
    const backdrop = document.getElementById('sidebarBackdrop');

    function isMobile() {
        return window.innerWidth < 992;
    }

    // Restore desktop collapsed preference
    if (app && !isMobile() && localStorage.getItem(STORAGE_KEY) === '1') {
        app.classList.add('sidebar-collapsed');
    }

    if (toggleBtn && app) {
        toggleBtn.addEventListener('click', function () {
            if (isMobile()) {
                app.classList.toggle('mobile-nav-open');
            } else {
                const collapsed = app.classList.toggle('sidebar-collapsed');
                localStorage.setItem(STORAGE_KEY, collapsed ? '1' : '0');
                initTooltips();
            }
        });
    }

    if (backdrop && app) {
        backdrop.addEventListener('click', function () {
            app.classList.remove('mobile-nav-open');
        });
    }

    // Close mobile sidebar on Escape
    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && app && app.classList.contains('mobile-nav-open')) {
            app.classList.remove('mobile-nav-open');
        }
    });

    // Enable tooltips on sidebar links when collapsed
    let tooltipInstances = [];
    function initTooltips() {
        tooltipInstances.forEach(t => t.dispose());
        tooltipInstances = [];
        if (!app || !window.bootstrap) return;

        const collapsed = app.classList.contains('sidebar-collapsed') && !isMobile();
        if (!collapsed) return;

        document.querySelectorAll('.en-sidebar [data-en-tooltip]').forEach(el => {
            const title = el.getAttribute('data-en-tooltip');
            if (!title) return;
            const instance = new bootstrap.Tooltip(el, {
                title: title,
                placement: 'right',
                trigger: 'hover'
            });
            tooltipInstances.push(instance);
        });
    }

    initTooltips();
    window.addEventListener('resize', function () {
        if (!isMobile() && app) {
            app.classList.remove('mobile-nav-open');
        }
        initTooltips();
    });

    // Reusable confirmation modal for forms/buttons with data-confirm="..."
    let pendingForm = null;
    document.addEventListener('submit', function (e) {
        const form = e.target;
        const msg = form.getAttribute('data-confirm');
        if (!msg || form.dataset.confirmed === '1') return;

        const modalEl = document.getElementById('enConfirmModal');
        if (!modalEl || !window.bootstrap) {
            if (!confirm(msg)) {
                e.preventDefault();
            }
            return;
        }

        e.preventDefault();
        pendingForm = form;
        document.getElementById('enConfirmTitle').textContent = form.getAttribute('data-confirm-title') || 'Confirm Action';
        document.getElementById('enConfirmMessage').textContent = msg;
        const confirmBtn = document.getElementById('enConfirmOkBtn');
        const isDanger = form.getAttribute('data-confirm-danger') !== '0';
        confirmBtn.className = isDanger ? 'en-btn en-btn-danger' : 'en-btn en-btn-primary';
        confirmBtn.textContent = form.getAttribute('data-confirm-btn') || 'Confirm';

        bootstrap.Modal.getOrCreateInstance(modalEl).show();
    });

    const confirmOkBtn = document.getElementById('enConfirmOkBtn');
    if (confirmOkBtn) {
        confirmOkBtn.addEventListener('click', function () {
            if (pendingForm) {
                pendingForm.dataset.confirmed = '1';
                const f = pendingForm;
                pendingForm = null;
                f.submit();
            }
        });
    }

    // Loading state on standard form submits marked with data-loading-text
    document.addEventListener('submit', function (e) {
        const form = e.target;
        if (form.getAttribute('data-confirm') && form.dataset.confirmed !== '1') return;
        const btn = form.querySelector('button[type="submit"][data-loading-text]');
        if (btn && !btn.disabled) {
            if (form.checkValidity && !form.checkValidity()) return;
            setTimeout(() => {
                btn.disabled = true;
                btn.innerHTML = '<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>' + btn.getAttribute('data-loading-text');
            }, 0);
        }
    });
})();
