(function () {
    "use strict";

    // "Create bespoke report" page behaviour that is specific to it: the title boxes of the Save
    // template as / Edit title dialogs. The tree itself is the shared tree-view.js, and the
    // dialogs open and close through confirm-modal.js.

    // The legacy page's text boxes only let letters, digits and spaces be typed (the server
    // rejects anything else too).
    var DISALLOWED = /[^A-Za-z0-9 ]/g;

    document.addEventListener("input", function (event) {
        var input = event.target;

        if (input instanceof HTMLInputElement && input.hasAttribute("data-bespoke-title-input")) {
            var cleaned = input.value.replace(DISALLOWED, "");

            if (cleaned !== input.value) {
                input.value = cleaned;
            }
        }
    });

    // Enter in a dialog's title box saves that dialog. Without this the browser would submit the
    // form with its first submit button, which belongs to a different action.
    document.addEventListener("keydown", function (event) {
        var input = event.target;

        if (event.key !== "Enter" || !(input instanceof HTMLInputElement) || !input.hasAttribute("data-bespoke-title-input")) {
            return;
        }

        var dialog = input.closest("dialog");
        var save = dialog ? dialog.querySelector("button[type='submit']") : null;

        event.preventDefault();

        if (save) {
            save.click();
        }
    });

    // A node's value is its identifier followed by its type's number, and 0 is the profile itself, which is not a
    // section. Generate bespoke report needs at least one section, question or guidance ticked; the server checks
    // the same, so this only saves the round trip. A download leaves the page as it is, so the warning is cleared
    // here once a report is asked for with something ticked.
    var NOT_A_SECTION = /0$/;

    document.addEventListener("submit", function (event) {
        var submitter = event.submitter;
        var warning = document.querySelector("[data-bespoke-selection-warning]");

        if (!warning || !submitter || !submitter.hasAttribute("data-bespoke-generate")) {
            return;
        }

        var ticked = Array.prototype.some.call(
            event.target.querySelectorAll("input[name='CheckedNodes']:checked"),
            function (input) {
                return !NOT_A_SECTION.test(input.value);
            });

        warning.hidden = ticked;

        if (!ticked) {
            event.preventDefault();
            warning.focus();
        }
    });

    // Save template as starts from the selected template's title with " Copy" added, and goes
    // back to it if the dialog is cancelled.
    var saveAsButton = document.querySelector("[data-bespoke-save-as]");
    var saveAsInput = document.getElementById("NewTemplateTitle");

    if (saveAsButton && saveAsInput) {
        var originalTitle = saveAsInput.value;

        saveAsButton.addEventListener("click", function () {
            saveAsInput.value = originalTitle === "" ? "" : originalTitle + " Copy";
        });

        var dialog = saveAsInput.closest("dialog");

        if (dialog) {
            dialog.addEventListener("close", function () {
                saveAsInput.value = originalTitle;
            });
        }
    }
})();
