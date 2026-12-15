(function () {
    'use strict';

    var radios = document.querySelectorAll('input[type="radio"][name="Input.Disease4"]');
    var checkboxes = document.querySelectorAll('input[type="checkbox"][name="Input.DiseaseTypes"]');
    if (radios.length === 0 || checkboxes.length === 0) {
        return;
    }

    // Non-infectious clears and disables the agent types; infectious or both selects and enables them.
    function apply(value, selectAll) {
        var nonInfectious = value === 'non-infectious';
        checkboxes.forEach(function (checkbox) {
            checkbox.disabled = nonInfectious;
            if (nonInfectious) {
                checkbox.checked = false;
            } else if (selectAll) {
                checkbox.checked = true;
            }
        });
    }

    radios.forEach(function (radio) {
        radio.addEventListener('change', function () {
            if (radio.checked) {
                apply(radio.value, true);
            }
        });
    });

    // Preserve the saved selection on load; only apply the disabled state.
    var selected = Array.prototype.find.call(radios, function (radio) { return radio.checked; });
    if (selected) {
        apply(selected.value, false);
    }
})();
