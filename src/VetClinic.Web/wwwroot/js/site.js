// Shows the success / error notifications rendered by _Notifications.cshtml.
document.addEventListener("DOMContentLoaded", function () {
    document.querySelectorAll(".toast").forEach(function (element) {
        bootstrap.Toast.getOrCreateInstance(element).show();
    });
});
