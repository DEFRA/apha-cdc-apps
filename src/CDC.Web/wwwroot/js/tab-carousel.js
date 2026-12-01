// Horizontally-scrolling tab strip for the profile section pages, replicating the legacy
// Profiles.WebControls.TabStrip "view more tabs" left/right carousel controls.
(function () {
    'use strict';

    var SCROLL_STEP = 200;

    function updateOverflowState(carousel, scroller) {
        var isOverflowing = scroller.scrollWidth > scroller.clientWidth + 1;
        carousel.classList.toggle('app-tab-carousel--overflowing', isOverflowing);
        return isOverflowing;
    }

    // As the legacy TabButtonsShowHide() did, shows the selected tab when the tabs do not all fit.
    function revealSelectedTab(scroller) {
        var selected = scroller.querySelector('.govuk-tabs__list-item--selected');

        if (!selected) {
            return;
        }

        var scrollerBox = scroller.getBoundingClientRect();
        var selectedBox = selected.getBoundingClientRect();

        if (selectedBox.left < scrollerBox.left) {
            scroller.scrollLeft -= scrollerBox.left - selectedBox.left;
        } else if (selectedBox.right > scrollerBox.right) {
            scroller.scrollLeft += selectedBox.right - scrollerBox.right;
        }
    }

    function scrollTabs(scroller, direction) {
        var reduceMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
        scroller.scrollBy({ left: direction * SCROLL_STEP, behavior: reduceMotion ? 'auto' : 'smooth' });
    }

    // Arrow keys, Home and End move focus between the tabs without activating them, because activating a tab loads
    // another page (or saves the Questions form first). Only the selected tab is in the Tab order, as the tabs
    // pattern expects; Tab then moves on to the tab's panel.
    function initialiseTabKeyboard(scroller) {
        var tabs = Array.from(scroller.querySelectorAll('[role="tab"]'));

        if (tabs.length === 0) {
            return;
        }

        var selectedIndex = tabs.findIndex(function (tab) {
            return tab.getAttribute('aria-selected') === 'true';
        });
        var tabStop = Math.max(selectedIndex, 0);

        tabs.forEach(function (tab, index) {
            tab.tabIndex = index === tabStop ? 0 : -1;
        });

        scroller.addEventListener('keydown', function (event) {
            var current = tabs.indexOf(event.target);
            var target = -1;

            if (current === -1 || event.altKey || event.ctrlKey || event.metaKey) {
                return;
            }

            if (event.key === 'ArrowRight') {
                target = (current + 1) % tabs.length;
            } else if (event.key === 'ArrowLeft') {
                target = (current - 1 + tabs.length) % tabs.length;
            } else if (event.key === 'Home') {
                target = 0;
            } else if (event.key === 'End') {
                target = tabs.length - 1;
            }

            if (target === -1) {
                return;
            }

            event.preventDefault();
            tabs[current].tabIndex = -1;
            tabs[target].tabIndex = 0;
            tabs[target].focus();
        });
    }

    function initialiseTabCarousel(carousel) {
        var scroller = carousel.querySelector('.app-tab-carousel__scroll');
        var leftButton = carousel.querySelector('[data-tab-scroll="left"]');
        var rightButton = carousel.querySelector('[data-tab-scroll="right"]');

        if (!scroller) {
            return;
        }

        initialiseTabKeyboard(scroller);

        var wasOverflowing = false;

        function refresh() {
            var isOverflowing = updateOverflowState(carousel, scroller);

            if (isOverflowing && !wasOverflowing) {
                revealSelectedTab(scroller);
            }

            wasOverflowing = isOverflowing;
        }

        refresh();

        if (window.ResizeObserver) {
            new ResizeObserver(refresh).observe(scroller);
        } else {
            window.addEventListener('resize', refresh);
        }

        // The tabs get wider once the page font has loaded, which can tip them into overflowing.
        void document.fonts?.ready.then(function () {
            refresh();

            if (wasOverflowing) {
                revealSelectedTab(scroller);
            }
        });

        if (leftButton) {
            leftButton.addEventListener('click', function () {
                scrollTabs(scroller, -1);
            });
        }

        if (rightButton) {
            rightButton.addEventListener('click', function () {
                scrollTabs(scroller, 1);
            });
        }
    }

    function initialiseTabCarousels() {
        document.querySelectorAll('.app-tab-carousel').forEach(initialiseTabCarousel);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initialiseTabCarousels);
    } else {
        initialiseTabCarousels();
    }
})();
