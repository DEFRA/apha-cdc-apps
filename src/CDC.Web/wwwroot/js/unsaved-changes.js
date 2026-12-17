// Asks before the user leaves an edit page by a link with changes that have not been saved, as the legacy save-prompt.js did:
// "Changes made to the profile will not be saved. Do you want to continue?". The form to watch is marked
// [data-app-unsaved-changes], whose value is the question to ask (so a profile and a species can word it differently).
//
// The page is only held back when the form no longer holds what it held when the page finished loading, or an answer panel holds a change
// its OK has not written to the form yet, so a page the user has not changed, or has changed and put back, is left at once. Leaving the
// page with the Save, Validate and section and tab buttons is not held back, as those submit the form. Leaving it through the browser's
// own buttons (back, refresh, close) is not either, as in legacy.
(function () {
    'use strict';

    var form = document.querySelector('form[data-app-unsaved-changes]');
    var dialog = document.getElementById('unsaved-changes-dialog');

    if (!form || !dialog || typeof dialog.showModal !== 'function') {
        return;
    }

    var message = dialog.querySelector('[data-unsaved-message]');
    var stay = dialog.querySelector('[data-unsaved-stay]');
    var leaveTo = null;
    var loaded = null;

    // Every field the form would submit, so a rich text box, a drop-down, a tick or a row added by script all count. Reading the
    // form's data also makes the rich text boxes copy what they show into the fields that are submitted.
    function snapshot() {
        return JSON.stringify(Array.from(new FormData(form), function (entry) {
            return [entry[0], entry[1] instanceof File ? entry[1].name : entry[1]];
        }));
    }

    // Taken once the page's own scripts have set up its fields, so what they fill in is not mistaken for a change.
    function remember() {
        window.setTimeout(function () {
            loaded = snapshot();
        }, 0);
    }

    // Whether a panel that edits one answer at a time (the OK and Cancel panels of the per-species and repeating questions) holds a change
    // it has not written to the form yet; such a panel cancels this event when it does. Asked after snapshot(), which syncs rich text.
    function hasPendingEdits() {
        return !form.dispatchEvent(new CustomEvent('app:pending-changes', { cancelable: true }));
    }

    function hasUnsavedChanges() {
        return loaded !== null && (snapshot() !== loaded || hasPendingEdits());
    }

    // A link that would replace this page, as opposed to one that opens another window, jumps within the page, downloads a file or
    // is handled by script.
    function leavesThePage(link) {
        if (link.hasAttribute('download') || (link.target && link.target !== '_self')) {
            return false;
        }

        var url = new URL(link.href, window.location.href);

        if (url.protocol !== 'http:' && url.protocol !== 'https:') {
            return false;
        }

        return url.origin !== window.location.origin
            || url.pathname !== window.location.pathname
            || url.search !== window.location.search;
    }

    document.addEventListener('click', function (event) {
        if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
            return;
        }

        var link = event.target instanceof Element ? event.target.closest('a[href]') : null;

        if (!link || !leavesThePage(link) || !hasUnsavedChanges()) {
            return;
        }

        event.preventDefault();
        leaveTo = link.href;
        message.textContent = form.dataset.appUnsavedChanges;
        dialog.showModal();
        stay.focus();
    });

    dialog.addEventListener('click', function (event) {
        var button = event.target instanceof Element ? event.target.closest('[data-unsaved-leave], [data-unsaved-stay]') : null;

        if (!button) {
            return;
        }

        var destination = leaveTo;

        leaveTo = null;
        dialog.close();

        if (destination && button.hasAttribute('data-unsaved-leave')) {
            window.location.href = destination;
        }
    });

    dialog.addEventListener('cancel', function () {
        leaveTo = null;
    });

    if (document.readyState === 'complete') {
        remember();
    } else {
        window.addEventListener('load', remember);
    }
})();
