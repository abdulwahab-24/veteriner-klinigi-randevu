// Turkish default messages for client-side validation (rules without their own DataAnnotations message).

// min/max limits come from the input's min/max attributes in the fixed form format ("2026-12-17",
// "0.01"); in the message they are shown the Turkish way ("17.12.2026", "0,01").
function trLimit(value) {
    var text = String(value);
    var date = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
    if (date) return date[3] + "." + date[2] + "." + date[1];
    if (/^-?\d+\.\d+$/.test(text)) return text.replace(".", ",");
    return text;
}

$.extend($.validator.messages, {
    required: "Bu alan zorunludur.",
    email: "Geçerli bir e-posta adresi girin.",
    number: "Geçerli bir sayı girin.",
    digits: "Yalnızca rakam girin.",
    date: "Geçerli bir tarih girin.",
    min: function (limit) { return trLimit(limit) + " veya daha büyük bir değer girin."; },
    max: function (limit) { return trLimit(limit) + " veya daha küçük bir değer girin."; },
    minlength: $.validator.format("En az {0} karakter girin."),
    maxlength: $.validator.format("En fazla {0} karakter girin."),
    equalTo: "Değerler eşleşmiyor."
});
