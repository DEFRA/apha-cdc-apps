// PanelFocus: a panel opened by Add, Edit or Look up arrives with its id in the address (page.html#global-user-panel) and is
// marked [data-app-focus-panel]. The browser's own jump to it is not reliable after a form post, and says nothing to a keyboard
// or screen reader user, so this scrolls the panel into view and moves focus to its heading, which is then read out.
// Without JavaScript the browser's jump is all there is.
(function () {
    'use strict';

    function openPanel() {
        const $panel = findPanel();

        // An error summary already takes focus, and has to keep it.
        if (!$panel || document.querySelector('.govuk-error-summary:not([hidden])')) {
            return;
        }

        const $target = $panel.querySelector('h2, h3') ?? $panel;

        if (!$target.hasAttribute('tabindex')) {
            $target.setAttribute('tabindex', '-1');
        }

        $target.focus({ preventScroll: true });
        $panel.scrollIntoView({ block: 'start' });
    }

    function findPanel() {
        let id;

        try {
            id = decodeURIComponent(window.location.hash.slice(1));
        } catch {
            return null;
        }

        const $panel = id ? document.getElementById(id) : null;

        return $panel?.hasAttribute('data-app-focus-panel') ? $panel : null;
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', openPanel);
    } else {
        openPanel();
    }
})();
