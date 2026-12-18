for (const row of document.querySelectorAll('#clinic-hours tbody tr')) {
    const [open, close] = row.querySelectorAll('input[type=time]');
    const closed = row.querySelector('input[type=checkbox]');
    function validateHours() {
        open.required = close.required = !closed.checked;
        close.setCustomValidity(!closed.checked && open.value && close.value && open.value >= close.value
            ? 'Kapanış saati açılış saatinden sonra olmalıdır.' : '');
    }
    row.addEventListener('input', validateHours);
    validateHours();
}
