// Toggles the header "Menu" navigation panel on both desktop and mobile.
// Without JavaScript the panel is simply shown in the page and the Menu button stays hidden (see the .js-enabled
// rules in site.css); this script is what turns it into a collapsible dropdown.
(function () {
    'use strict';

    document.addEventListener('DOMContentLoaded', function () {
        var toggle = document.getElementById('app-menu-toggle');
        var panel = document.getElementById('app-menu-panel');

        if (!toggle || !panel) {
            return;
        }

        var ARIA_EXPANDED = 'aria-expanded';
        var OPEN_CLASS = 'app-header__menu-panel--open';

        function setOpen(open) {
            toggle.setAttribute(ARIA_EXPANDED, String(open));
            panel.classList.toggle(OPEN_CLASS, open);
        }

        function isOpen() {
            return toggle.getAttribute(ARIA_EXPANDED) === 'true';
        }

        toggle.hidden = false;
        setOpen(false);

        toggle.addEventListener('click', function (event) {
            // Stop this click reaching the document listener below, which would immediately re-close the panel.
            event.stopPropagation();
            setOpen(!isOpen());
        });

        // Close the panel on any click outside the toggle button and the panel itself.
        document.addEventListener('click', function (event) {
            if (isOpen() && !panel.contains(event.target) && event.target !== toggle) {
                setOpen(false);
            }
        });

        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && isOpen()) {
                setOpen(false);
                toggle.focus();
            }
        });
    });
})();
