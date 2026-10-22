(function() {
    const header = document.getElementById('siteHeader');
    const menuToggle = document.getElementById('menuToggle');
    const mainNav = document.getElementById('mainNav');
    const searchToggle = document.getElementById('searchToggle');
    const searchPanel = document.getElementById('searchPanel');

    function closeMenu() {
        if (!mainNav || !menuToggle) return;
        mainNav.classList.remove('open');
        menuToggle.setAttribute('aria-expanded', 'false');
    }

    function closeSearch() {
        if (!searchPanel || !searchToggle) return;
        searchPanel.hidden = true;
        searchToggle.setAttribute('aria-expanded', 'false');
    }

    if (menuToggle && mainNav) {
        menuToggle.addEventListener('click', function() {
            const isOpen = mainNav.classList.toggle('open');
            menuToggle.setAttribute('aria-expanded', String(isOpen));
        });
    }

    if (searchToggle && searchPanel) {
        searchToggle.addEventListener('click', function() {
            const willOpen = searchPanel.hidden;
            searchPanel.hidden = !willOpen;
            searchToggle.setAttribute('aria-expanded', String(willOpen));
            if (willOpen) {
                const input = searchPanel.querySelector('input');
                if (input) input.focus();
            }
        });
    }

    document.addEventListener('keydown', function(e) {
        if (e.key === 'Escape') {
            closeMenu();
            closeSearch();
        }
    });

    window.addEventListener('resize', function() {
        if (window.innerWidth >= 992) closeMenu();
    });

    if (header) {
        window.addEventListener('scroll', function() {
            header.classList.toggle('scrolled', window.scrollY > 4);
        }, { passive: true });
    }
})();