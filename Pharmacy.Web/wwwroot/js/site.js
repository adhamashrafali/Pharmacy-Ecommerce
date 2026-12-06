"use strict";
// Navigation and forms remain fully functional without JavaScript.
document.querySelectorAll(".account-nav a,.workspace-nav a,.category-nav a").forEach(link => {
    const url = new URL(link.href);
    if (url.pathname === location.pathname && url.search === location.search) link.setAttribute("aria-current", "page");
});
document.querySelectorAll('input[type="file"]:not([multiple])').forEach(input => {
    input.addEventListener("change", () => {
        const file = input.files[0];
        const valid = !file || (file.size <= 5 * 1024 * 1024 && ["image/jpeg", "image/png"].includes(file.type));
        input.setCustomValidity(valid ? "" : (document.documentElement.lang === "ar" ? "اختر صورة PNG أو JPEG لا تتجاوز 5 ميجابايت" : "Choose a PNG or JPEG image no larger than 5 MB."));
        input.reportValidity();
    });
});

document.querySelectorAll('[data-driver-assignment]').forEach(form=>{
    form.querySelector('[data-driver-search]').addEventListener('input',event=>{
        const query=event.target.value.trim().toLocaleLowerCase();
        form.querySelectorAll('option').forEach(option=>option.hidden=!!option.value&&!option.selected&&!option.textContent.toLocaleLowerCase().includes(query));
    });
});
document.querySelectorAll('[data-delivery-confirm]').forEach(form=>{
    form.querySelector('[data-confirm-button]').disabled=false;
    form.addEventListener('submit',event=>{if(!window.confirm(form.dataset.deliveryConfirm))event.preventDefault();});
});
