(function () {
    "use strict";

    // The help icon of a question on the Questions tab opens that question's user guidance in a pop-up window, as the legacy page opened
    // ProfileQuestionHelp.aspx (600 by 500, centred, reused by every icon). It is a window of its own so the question stays usable beside
    // it, and it can be moved, minimised or left open. Only when the browser blocks the window does the guidance appear in a dialog instead.
    // The dialog's guidance is a fragment the server has already made safe to show, loaded when the icon is used rather than sent with
    // every question.
    var dialog = document.getElementById("user-guidance-dialog");
    if (!dialog || typeof dialog.showModal !== "function") {
        return;
    }

    var WINDOW_NAME = "helpPopup";
    var WINDOW_WIDTH = 600;
    var WINDOW_HEIGHT = 500;
    var content = dialog.querySelector("[data-user-guidance-content]");
    var failure = dialog.querySelector("[data-user-guidance-error]");
    var requests = 0;

    document.addEventListener("click", function (event) {
        var trigger = event.target instanceof Element ? event.target.closest("[data-question-help]") : null;
        if (trigger && !openWindow(trigger.dataset.questionHelp)) {
            load(trigger.dataset.questionHelp);
        }
    });

    // Returns false when the browser refused to open the window.
    function openWindow(questionId) {
        var url = new URL(dialog.dataset.helpUrl, window.location.href);
        url.searchParams.set("profileQuestionId", questionId);
        url.searchParams.set("standalone", "true");

        var left = Math.max(0, Math.round((window.screen.width - WINDOW_WIDTH) / 2));
        var top = Math.max(0, Math.round((window.screen.height - WINDOW_HEIGHT) / 2) - 100);
        var features = "popup=yes,resizable=yes,scrollbars=yes,width=" + WINDOW_WIDTH + ",height=" + WINDOW_HEIGHT +
            ",left=" + left + ",top=" + top;
        var help = window.open(url.href, WINDOW_NAME, features);

        if (!help) {
            return false;
        }

        help.focus();

        return true;
    }

    function load(questionId) {
        // A slow answer to an earlier click must not replace the guidance of a later one.
        var request = ++requests;
        var url = new URL(dialog.dataset.helpUrl, window.location.href);
        url.searchParams.set("profileQuestionId", questionId);

        fetch(url, { credentials: "same-origin" })
            .then(function (response) {
                // A redirect means the session has ended and the browser was sent to sign in, which is not guidance to show.
                if (!response.ok || response.redirected) {
                    throw new Error("User guidance unavailable");
                }
                return response.text();
            })
            .then(function (html) {
                show(request, html);
            })
            .catch(function () {
                show(request, null);
            });
    }

    function show(request, html) {
        if (request !== requests) {
            return;
        }

        if (html === null) {
            content.replaceChildren();
            failure.hidden = false;
        } else {
            var template = document.createElement("template");
            template.innerHTML = html;
            openLinksInNewTab(template.content);
            content.replaceChildren(template.content);
            failure.hidden = true;
        }

        if (!dialog.open) {
            dialog.showModal();
        }
    }

    // A link followed in this window would leave the page, and with it any answers that have not been saved.
    function openLinksInNewTab(fragment) {
        fragment.querySelectorAll("a[href]").forEach(function (link) {
            var hint = document.createElement("span");
            hint.className = "govuk-visually-hidden";
            hint.textContent = " (opens in new tab)";

            link.target = "_blank";
            link.rel = "noopener noreferrer";
            link.appendChild(hint);
        });
    }
})();
