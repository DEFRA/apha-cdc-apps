(function () {
    "use strict";

    // A form that answers with a file download leaves the page as it is, so the errors from an earlier
    // attempt would stay on show after the report has been made. Every error on the page is out of date
    // the moment the form is submitted again: a failure comes back as a whole new page with its own errors,
    // and a download changes nothing. So the errors are cleared as the form is submitted.
    // Add data-app-clear-errors-on-submit to the form.

    var ERROR_CLASSES = ["govuk-form-group--error", "govuk-input--error", "govuk-select--error", "govuk-textarea--error"];

    function clearErrors(form) {
        var summaries = document.querySelectorAll(".govuk-error-summary");

        summaries.forEach(function (summary) {
            summary.remove();
        });

        form.querySelectorAll(".govuk-error-message").forEach(function (message) {
            message.remove();
        });

        ERROR_CLASSES.forEach(function (className) {
            form.querySelectorAll("." + className).forEach(function (element) {
                element.classList.remove(className);
            });
        });

        form.querySelectorAll("[aria-describedby]").forEach(function (element) {
            var remaining = element.getAttribute("aria-describedby").split(/\s+/).filter(function (id) {
                return id !== "" && !/-error$/.test(id);
            });

            if (remaining.length > 0) {
                element.setAttribute("aria-describedby", remaining.join(" "));
            } else {
                element.removeAttribute("aria-describedby");
            }
        });

        document.title = document.title.replace(/^Error: /, "");
    }

    document.addEventListener("submit", function (event) {
        var form = event.target;

        if (form instanceof HTMLFormElement && form.hasAttribute("data-app-clear-errors-on-submit")) {
            clearErrors(form);
        }
    });
})();
