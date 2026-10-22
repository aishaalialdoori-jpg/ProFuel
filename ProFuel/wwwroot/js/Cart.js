(function() {
    'use strict';

    var drawer = document.getElementById('cartDrawer');
    var overlay = document.getElementById('cartOverlay');
    var body = document.getElementById('cartBody');
    var closeBtn = document.getElementById('cartClose');
    var toggle = document.getElementById('cartToggle');
    if (!drawer || !overlay || !body) return;

    var urls = {
        drawer: drawer.getAttribute('data-url-drawer'),
        add: drawer.getAttribute('data-url-add'),
        update: drawer.getAttribute('data-url-update'),
        remove: drawer.getAttribute('data-url-remove'),
        apply: drawer.getAttribute('data-url-apply'),
        removeDiscount: drawer.getAttribute('data-url-remove-discount'),
        checkout: drawer.getAttribute('data-url-checkout')
    };
    var errorText = drawer.getAttribute('data-msg-error') || 'Something went wrong. Please try again.';
    var lastFocus = null;

    // Small message at the bottom of the screen (products.js defines the same function)
    if (!window.pfToast) {
        window.pfToast = function(message) {
            var toast = document.createElement('div');
            toast.className = 'pf-toast';
            toast.setAttribute('role', 'status');
            var text = document.createElement('span');
            text.textContent = message;
            toast.appendChild(text);
            document.body.appendChild(toast);
            setTimeout(function() {
                toast.classList.add('hide');
                setTimeout(function() { toast.remove(); }, 400);
            }, 3500);
        };
    }

    function token() {
        var el = document.querySelector('#pfCartToken input[name="__RequestVerificationToken"]');
        return el ? el.value : '';
    }

    function post(url, fields) {
        var data = new FormData();
        Object.keys(fields || {}).forEach(function(key) { data.append(key, fields[key]); });
        data.append('__RequestVerificationToken', token());
        return fetch(url, { method: 'POST', body: data, headers: { 'X-Requested-With': 'XMLHttpRequest' } });
    }

    function setBadge(count) {
        var badge = document.getElementById('cartBadge');
        if (!badge) return;
        badge.textContent = count;
        badge.hidden = count === 0;
    }

    function render(html) {
        body.innerHTML = html;
        var root = body.querySelector('.cart-contents');
        setBadge(root ? (parseInt(root.getAttribute('data-count'), 10) || 0) : 0);
    }

    // Reads the answer of a cart request. Returns the HTML, or null after showing an error
    function handle(res) {
        if (res.ok) {
            return res.text().then(function(html) { render(html); return html; });
        }
        return res.json().catch(function() { return {}; }).then(function(data) {
            window.pfToast(data.message || errorText);
            return null;
        });
    }

    function load() {
        return fetch(urls.drawer, { headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function(res) { return res.ok ? res.text() : ''; })
            .then(function(html) { if (html) render(html); });
    }

    function openCart(skipLoad) {
        lastFocus = document.activeElement;
        overlay.hidden = false;
        drawer.classList.add('open');
        drawer.setAttribute('aria-hidden', 'false');
        document.body.classList.add('no-scroll');
        if (!skipLoad) load();
        if (closeBtn) closeBtn.focus();
    }

    function closeCart() {
        drawer.classList.remove('open');
        drawer.setAttribute('aria-hidden', 'true');
        overlay.hidden = true;
        document.body.classList.remove('no-scroll');
        if (lastFocus && lastFocus.focus) lastFocus.focus();
    }

    function busy(on) {
        drawer.classList.toggle('busy', on);
    }

    function run(request) {
        busy(true);
        return request
            .then(handle)
            .catch(function() { window.pfToast(errorText); return null; })
            .then(function(html) { busy(false); return html; });
    }

    // ---------------------------------------------------------------
    // Public API used by the product buttons (products.js calls pfAdd)
    // ---------------------------------------------------------------
    window.ProFuelCart = {
        add: function(variantId, quantity, buyNow) {
            return run(post(urls.add, { variantId: variantId, quantity: quantity })).then(function(html) {
                if (!html) return;
                if (buyNow) {
                    window.location.href = urls.checkout;
                } else {
                    openCart(true);
                }
            });
        },
        open: function() { openCart(false); },
        close: closeCart
    };

    // ---------------------------------------------------------------
    // Events
    // ---------------------------------------------------------------
    if (toggle) toggle.addEventListener('click', function() { openCart(false); });
    overlay.addEventListener('click', closeCart);
    if (closeBtn) closeBtn.addEventListener('click', closeCart);

    document.addEventListener('keydown', function(e) {
        if (!drawer.classList.contains('open')) return;
        if (e.key === 'Escape') { closeCart(); return; }

        // Keep keyboard focus inside the drawer
        if (e.key === 'Tab') {
            var items = drawer.querySelectorAll('button:not([disabled]), a[href], input');
            if (!items.length) return;
            var first = items[0], last = items[items.length - 1];
            if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
            else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
        }
    });

    body.addEventListener('click', function(e) {
        if (e.target.closest('[data-cart-close]')) { closeCart(); return; }

        var btn = e.target.closest('[data-cart-action]');
        if (!btn || btn.disabled) return;

        var action = btn.getAttribute('data-cart-action');
        var variantId = btn.getAttribute('data-variant-id');
        var qty = parseInt(btn.getAttribute('data-qty'), 10) || 1;

        if (action === 'inc') run(post(urls.update, { variantId: variantId, quantity: qty + 1 }));
        else if (action === 'dec') run(post(urls.update, { variantId: variantId, quantity: qty - 1 }));
        else if (action === 'remove') run(post(urls.remove, { variantId: variantId }));
        else if (action === 'remove-discount') run(post(urls.removeDiscount, {}));
        else if (action === 'apply-offer') run(post(urls.apply, { code: btn.getAttribute('data-code') }));
    });

    body.addEventListener('submit', function(e) {
        if (e.target.id !== 'cartDiscountForm') return;
        e.preventDefault();
        var input = e.target.querySelector('input[name="code"]');
        run(post(urls.apply, { code: input ? input.value : '' }));
    });
})();