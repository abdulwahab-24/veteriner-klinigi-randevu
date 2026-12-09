// All page scripts live here (no inline <script> or onclick=), so the Content-Security-Policy
// can block any script that is not a file of this site (see Infrastructure/SecurityHeaders.cs).

// Shows the success / error notifications rendered by _Notifications.cshtml.
document.addEventListener("DOMContentLoaded", function () {
    document.querySelectorAll(".toast").forEach(function (element) {
        bootstrap.Toast.getOrCreateInstance(element).show();
    });
});

// <button data-confirm="Silinsin mi?" data-confirm-ok="Sil">: asks in a dialog (_ConfirmDialog.cshtml)
// before the form is sent. If the dialog is missing, the browser's own confirm() is used.
(function () {
    var dialog = document.getElementById("confirmDialog");
    var waiting = null;

    function proceed(button) {
        button.setAttribute("data-confirmed", "true");
        button.click();
    }

    document.addEventListener("click", function (event) {
        var button = event.target.closest("[data-confirm]");
        if (!button) return;
        if (button.getAttribute("data-confirmed") === "true") {
            button.removeAttribute("data-confirmed");
            return;
        }
        event.preventDefault();
        var question = button.getAttribute("data-confirm");
        if (!dialog || !window.bootstrap) {
            if (confirm(question)) proceed(button);
            return;
        }
        waiting = button;
        dialog.querySelector("[data-confirm-message]").textContent = question;
        dialog.querySelector("[data-confirm-accept]").textContent = button.getAttribute("data-confirm-ok") || "Devam et";
        bootstrap.Modal.getOrCreateInstance(dialog).show();
    });

    if (dialog) {
        dialog.querySelector("[data-confirm-accept]").addEventListener("click", function () {
            var button = waiting;
            waiting = null;
            bootstrap.Modal.getOrCreateInstance(dialog).hide();
            if (button) proceed(button);
        });
        // The safe choice ("Vazgeç") gets the focus, so Enter or Escape never deletes by accident.
        dialog.addEventListener("shown.bs.modal", function () {
            dialog.querySelector("[data-bs-dismiss]").focus();
        });
        // Focus goes back to the button that opened the dialog.
        dialog.addEventListener("hidden.bs.modal", function () {
            if (waiting) { waiting.focus(); waiting = null; }
        });
    }
})();

// While a form is being sent its submit button shows a busy state, so it is not pressed twice.
// Forms that jQuery Validation stopped (defaultPrevented) are left alone.
document.addEventListener("submit", function (event) {
    if (event.defaultPrevented) return;
    var button = event.submitter;
    if (button && button.classList.contains("btn")) {
        window.setTimeout(function () { button.classList.add("is-busy"); button.setAttribute("aria-busy", "true"); }, 0);
    }
});
// Coming back with the browser's Back button must not leave a button stuck in the busy state.
window.addEventListener("pageshow", function () {
    document.querySelectorAll(".btn.is-busy").forEach(function (b) { b.classList.remove("is-busy"); b.removeAttribute("aria-busy"); });
});

// <button data-copy-target="elementId">: copies that field's value to the clipboard.
document.addEventListener("click", function (event) {
    var button = event.target.closest("[data-copy-target]");
    if (!button) return;
    var field = document.getElementById(button.getAttribute("data-copy-target"));
    navigator.clipboard.writeText(field.value);
    button.innerText = "Kopyalandı";
});

// <select data-auto-submit>: sends the filter form as soon as the value changes.
document.addEventListener("change", function (event) {
    if (event.target.matches("[data-auto-submit]")) {
        event.target.form.submit();
    }
});

// Working hours editor: a day switched to "Kapalı" is dimmed at once (the server ignores its times).
document.addEventListener("change", function (event) {
    if (event.target.matches("[data-closed-toggle]")) {
        event.target.closest("[data-hours-row]").classList.toggle("is-closed", event.target.checked);
    }
});

// Booking page (Appointments/Create): the review box shows the chosen time; if a choice above is
// changed after the search, the shown slots no longer match it, so a new search is asked for.
(function () {
    var summary = document.querySelector("[data-booking-summary]");
    if (!summary) return;
    var slotText = summary.querySelector("[data-summary-slot]");
    var send = document.querySelector("[data-booking-submit]");
    document.addEventListener("change", function (event) {
        if (event.target.name === "Slot" && slotText) {
            slotText.textContent = event.target.getAttribute("data-summary");
            slotText.classList.remove("is-missing");
        }
        if (event.target.closest("[data-booking-search]") && slotText) {
            summary.classList.add("is-stale");
            if (send) send.disabled = true;
        }
    });
})();
