(function() {
    'use strict';

    // ---------------------------------------------------------------
    // Small message at the bottom of the screen
    // ---------------------------------------------------------------
    window.pfToast = function(message, href, linkText) {
        var toast = document.createElement('div');
        toast.className = 'pf-toast';
        toast.setAttribute('role', 'status');

        var text = document.createElement('span');
        text.textContent = message;
        toast.appendChild(text);

        if (href && linkText) {
            var link = document.createElement('a');
            link.href = href;
            link.textContent = linkText;
            toast.appendChild(link);
        }

        document.body.appendChild(toast);
        setTimeout(function() {
            toast.classList.add('hide');
            setTimeout(function() { toast.remove(); }, 400);
        }, 3500);
    };

    window.pfAdd = function(variantId, quantity, buyNow) {
        if (window.ProFuelCart && typeof window.ProFuelCart.add === 'function') {
            return window.ProFuelCart.add(variantId, quantity, !!buyNow);
        }
        window.pfToast('The cart is built in Part 8. This button will start working then.');
    };

    function ajaxToken() {
        var el = document.querySelector('#pfAjaxToken input[name="__RequestVerificationToken"]');
        if (!el) el = document.querySelector('#pfCartToken input[name="__RequestVerificationToken"]');
        return el ? el.value : '';
    }

    // Quick "Add to cart" buttons on product cards
    document.addEventListener('click', function(e) {
        var btn = e.target.closest('.js-quick-add');
        if (!btn || btn.disabled) return;
        var id = parseInt(btn.getAttribute('data-variant-id'), 10);
        if (id) window.pfAdd(id, 1, false);
    });

    // ---------------------------------------------------------------
    // Wishlist (details page heart + wishlist page "Remove")
    // ---------------------------------------------------------------
    function toggleWishlist(url, productId) {
        var data = new FormData();
        data.append('productId', productId);
        data.append('__RequestVerificationToken', ajaxToken());
        return fetch(url, { method: 'POST', body: data, headers: { 'X-Requested-With': 'XMLHttpRequest' } });
    }

    var heart = document.getElementById('wishlistBtn');
    if (heart) {
        heart.addEventListener('click', function() {
            toggleWishlist(heart.getAttribute('data-url'), heart.getAttribute('data-product-id'))
                .then(function(res) {
                    if (res.status === 401) { window.location.href = heart.getAttribute('data-login'); return null; }
                    if (!res.ok) throw new Error('failed');
                    return res.json();
                })
                .then(function(data) {
                    if (!data) return;
                    heart.classList.toggle('active', data.wishlisted);
                    heart.setAttribute('aria-pressed', data.wishlisted ? 'true' : 'false');
                    heart.querySelector('.wishlist-label').textContent =
                        heart.getAttribute(data.wishlisted ? 'data-label-in' : 'data-label-add');
                    if (data.wishlisted) {
                        window.pfToast(heart.getAttribute('data-msg-added'),
                            heart.getAttribute('data-wishlist-url'), heart.getAttribute('data-msg-view'));
                    } else {
                        window.pfToast(heart.getAttribute('data-msg-removed'));
                    }
                })
                .catch(function() { /* ignore network errors */ });
        });
    }

    document.addEventListener('click', function(e) {
        var btn = e.target.closest('.js-wishlist-remove');
        if (!btn) return;
        toggleWishlist(btn.getAttribute('data-url'), btn.getAttribute('data-product-id'))
            .then(function(res) { if (res.ok) window.location.reload(); });
    });

    // ---------------------------------------------------------------
    // Catalog page
    // ---------------------------------------------------------------
    var grid = document.getElementById('productGrid');
    var viewGrid = document.getElementById('viewGrid');
    var viewList = document.getElementById('viewList');

    function setView(mode) {
        if (!grid || !viewGrid || !viewList) return;
        var isList = mode === 'list';
        grid.classList.toggle('list-view', isList);
        viewGrid.classList.toggle('active', !isList);
        viewList.classList.toggle('active', isList);
        viewGrid.setAttribute('aria-pressed', isList ? 'false' : 'true');
        viewList.setAttribute('aria-pressed', isList ? 'true' : 'false');
        try { localStorage.setItem('pf_view', mode); } catch (err) { }
    }

    if (viewGrid && viewList) {
        var saved = null;
        try { saved = localStorage.getItem('pf_view'); } catch (err) { }
        setView(saved === 'list' ? 'list' : 'grid');
        viewGrid.addEventListener('click', function() { setView('grid'); });
        viewList.addEventListener('click', function() { setView('list'); });
    }

    var form = document.getElementById('filterForm');
    if (form) {
        var seeBtn = document.getElementById('seeItemsBtn');
        var format = seeBtn ? seeBtn.getAttribute('data-format') : null;
        var countUrl = form.getAttribute('data-count-url');
        var timer = null;

        // "See X items" updates live while filters change
        function refreshCount() {
            var params = new URLSearchParams();
            new FormData(form).forEach(function(value, key) {
                if (value !== '') params.append(key, value);
            });
            fetch(countUrl + '?' + params.toString(), { headers: { 'Accept': 'application/json' } })
                .then(function(res) { return res.json(); })
                .then(function(data) {
                    if (seeBtn && format) seeBtn.textContent = format.replace('{0}', data.count);
                })
                .catch(function() { });
        }

        function scheduleCount(e) {
            if (e.target && e.target.name === 'sort') return;
            clearTimeout(timer);
            timer = setTimeout(refreshCount, 300);
        }
        form.addEventListener('input', scheduleCount);
        form.addEventListener('change', scheduleCount);

        // Changing the sort order reloads the page right away
        var sortSelect = document.getElementById('sortSelect');
        if (sortSelect) {
            sortSelect.addEventListener('change', function() { form.submit(); });
        }

        // Phones: Filters button shows / hides the filter panel
        var filterToggle = document.getElementById('filterToggle');
        var filters = document.getElementById('filters');
        if (filterToggle && filters) {
            filterToggle.addEventListener('click', function() {
                var open = filters.classList.toggle('open');
                filterToggle.setAttribute('aria-expanded', open ? 'true' : 'false');
            });
        }
    }

    // ---------------------------------------------------------------
    // Product details page
    // ---------------------------------------------------------------
    var detail = document.getElementById('productDetail');
    var sizeRow = document.getElementById('sizeRow');
    if (detail && sizeRow) {
        var lowThreshold = parseInt(detail.getAttribute('data-low-threshold'), 10) || 5;
        var sizeButtons = sizeRow.querySelectorAll('.size-btn');
        var priceEl = document.getElementById('priceDisplay');
        var stockEl = document.getElementById('stockStatus');
        var qtyInput = document.getElementById('qtyInput');
        var minus = document.getElementById('qtyMinus');
        var plus = document.getElementById('qtyPlus');
        var addBtn = document.getElementById('addToCartBtn');
        var buyBtn = document.getElementById('buyNowBtn');

        var current = null;   // the selected size button

        function maxQty() {
            var stock = current ? parseInt(current.getAttribute('data-stock'), 10) : 0;
            return Math.max(1, Math.min(stock, 20));
        }

        function clampQty() {
            var value = parseInt(qtyInput.value, 10);
            if (isNaN(value) || value < 1) value = 1;
            if (value > maxQty()) value = maxQty();
            qtyInput.value = value;
        }

        function selectSize(btn) {
            current = btn;
            sizeButtons.forEach(function(b) { b.classList.toggle('active', b === btn); });

            priceEl.textContent = btn.getAttribute('data-price');

            var stock = parseInt(btn.getAttribute('data-stock'), 10);
            var soldOut = stock <= 0;
            stockEl.classList.toggle('out', soldOut);
            stockEl.classList.toggle('low', !soldOut && stock <= lowThreshold);
            if (soldOut) {
                stockEl.textContent = stockEl.getAttribute('data-out');
            } else if (stock <= lowThreshold) {
                stockEl.textContent = stockEl.getAttribute('data-low').replace('{0}', stock);
            } else {
                stockEl.textContent = stockEl.getAttribute('data-in');
            }

            addBtn.disabled = soldOut;
            buyBtn.disabled = soldOut;
            qtyInput.disabled = soldOut;
            minus.disabled = soldOut;
            plus.disabled = soldOut;
            clampQty();
        }

        sizeButtons.forEach(function(b) {
            b.addEventListener('click', function() { selectSize(b); });
        });

        minus.addEventListener('click', function() { qtyInput.value = (parseInt(qtyInput.value, 10) || 1) - 1; clampQty(); });
        plus.addEventListener('click', function() { qtyInput.value = (parseInt(qtyInput.value, 10) || 1) + 1; clampQty(); });
        qtyInput.addEventListener('change', clampQty);

        addBtn.addEventListener('click', function() {
            clampQty();
            window.pfAdd(parseInt(current.getAttribute('data-variant-id'), 10), parseInt(qtyInput.value, 10), false);
        });
        buyBtn.addEventListener('click', function() {
            clampQty();
            window.pfAdd(parseInt(current.getAttribute('data-variant-id'), 10), parseInt(qtyInput.value, 10), true);
        });

        // Start with the size that the server marked as active
        var start = sizeRow.querySelector('.size-btn.active') || sizeButtons[0];
        if (start) selectSize(start);
    }
})();