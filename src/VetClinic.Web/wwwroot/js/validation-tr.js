// Turkish default messages for client-side validation (rules without their own DataAnnotations message).
$.extend($.validator.messages, {
    required: "Bu alan zorunludur.",
    email: "Geçerli bir e-posta adresi girin.",
    number: "Geçerli bir sayı girin.",
    digits: "Yalnızca rakam girin.",
    date: "Geçerli bir tarih girin.",
    min: $.validator.format("{0} veya daha büyük bir değer girin."),
    max: $.validator.format("{0} veya daha küçük bir değer girin."),
    minlength: $.validator.format("En az {0} karakter girin."),
    maxlength: $.validator.format("En fazla {0} karakter girin."),
    equalTo: "Değerler eşleşmiyor."
});
