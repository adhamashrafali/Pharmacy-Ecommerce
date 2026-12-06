"use strict";
// Presentation only. Every posted choice is revalidated by the development adapter.
document.querySelectorAll('[data-image-upload]').forEach(container => {
    const input = container.querySelector('input[type=file]');
    const preview = container.querySelector('[data-image-previews]');
    let files = [], urls = [];
    const ar = document.documentElement.lang === 'ar';
    function render() {
        urls.forEach(url => URL.revokeObjectURL(url)); urls = []; preview.replaceChildren();
        const transfer = new DataTransfer(); files.forEach(file => transfer.items.add(file)); input.files = transfer.files;
        const valid = files.length <= 5 && files.every(file => file.size > 0 && file.size <= 5 * 1024 * 1024 && ['image/png','image/jpeg'].includes(file.type));
        input.setCustomValidity(valid ? '' : ar ? 'حتى خمس صور PNG أو JPEG، 5 ميجابايت لكل صورة' : 'Up to five PNG/JPEG images, 5 MB each.');
        files.forEach((file,index) => {
            const item = document.createElement('figure'), caption = document.createElement('figcaption'), remove = document.createElement('button');
            if (['image/png','image/jpeg'].includes(file.type)) { const img = document.createElement('img'); img.className = 'attachment-preview'; img.alt = file.name; img.src = URL.createObjectURL(file); urls.push(img.src); item.append(img); }
            caption.textContent = file.name; remove.type = 'button'; remove.className = 'btn btn-sm btn-outline-danger'; remove.textContent = ar ? 'إزالة' : 'Remove';
            remove.addEventListener('click', () => { files.splice(index,1); render(); }); item.append(caption,remove); preview.append(item);
        });
    }
    input.addEventListener('change', () => { files.push(...Array.from(input.files)); render(); input.reportValidity(); });
    window.addEventListener('pagehide', () => urls.forEach(url => URL.revokeObjectURL(url)));
});
document.querySelectorAll('[data-review-form]').forEach(form => {
    const lines = form.querySelector('[data-review-lines]'), template = form.querySelector('[data-review-template]');
    const ar = document.documentElement.lang === 'ar';
    const money = value => new Intl.NumberFormat(ar ? 'ar-EG':'en-EG', {style:'currency',currency:'EGP'}).format(value);
    const rows = () => [...lines.querySelectorAll('[data-review-line]')];
    const quantity = row => row.querySelector('[name$=".Quantity"]');
    const reindex = () => rows().forEach((row,index) => row.querySelectorAll('[name]').forEach(input => { input.name = input.name.replace(/Lines\[\d+\]/, 'Lines['+index+']'); }));
    function filter() {
        const query = form.querySelector('[data-catalog-search]').value.trim().toLocaleLowerCase();
        const category = form.querySelector('[data-category-filter]').value, brand = form.querySelector('[data-brand-filter]').value;
        lines.querySelectorAll('[data-catalog-picker] option').forEach(option => {
            option.hidden = option.value !== '0' && !option.selected && (!option.dataset.search.toLocaleLowerCase().includes(query) || (category && !option.dataset.category.split(",").includes(category)) || (brand && option.dataset.brand !== brand));
        });
    }
    function render() {
        rows().forEach(row => {
            const option=row.querySelector('select').selectedOptions[0], input=quantity(row);
            if(option.dataset.max)input.max=option.dataset.max;else input.removeAttribute("max");
            row.querySelector('[data-line-total]').textContent=option.value==='0'?'':money(Number(option.dataset.price)*Number(input.value))+(input.max?' · '+(ar?'الحد الأقصى: ':'Maximum: ')+input.max:'');
        });
        reindex(); filter();
    }
    let timer, revision=0;
    async function quote(version) {
        const data=new FormData(form); data.set('command','quote');
        try {
            const response=await fetch(form.action,{method:'POST',body:data});
            if(!response.ok)throw new Error('quote');
            const result=await response.json(); if(version!==revision)return;
            form.querySelectorAll('[data-quote]').forEach(el=>el.textContent=result.cancelRequired?'—':result[el.dataset.quote] == null?'—':money(result[el.dataset.quote]));
            const errors=form.querySelector('[data-quote-errors]'); errors.replaceChildren();
            [...result.errors,...(result.cancelRequired?[ar?'سياسة العميل تتطلب إلغاء الطلب بالكامل عند الحفظ.':'Customer policy requires cancelling the entire order when saved.']:[])].forEach(message=>{const li=document.createElement('li');li.textContent=message;errors.append(li);});
        } catch { if(version===revision)form.querySelector('[data-editor-state]').textContent=ar?'تعذر تحديث الحساب. استخدم زر حساب الإجمالي.':'Could not update preview. Use Calculate total.'; }
    }
    function changed() { render();clearTimeout(timer);const version=++revision;timer=setTimeout(()=>quote(version),250); }
    form.querySelector('[data-add-review-line]').addEventListener('click',()=>{if(rows().length>=50)return;lines.append(template.content.cloneNode(true));changed();});
    lines.addEventListener('click',event=>{
        const remove=event.target.closest('[data-remove-review-line]'), step=event.target.closest('[data-quantity-step]');
        if(remove){remove.closest('[data-review-line]').remove();changed();}
        if(step){const input=quantity(step.closest('[data-review-line]'));input.value=Math.max(0,Math.min(input.max?Number(input.max):2147483647,Number(input.value)+Number(step.dataset.quantityStep)));changed();}
    });
    lines.addEventListener('change',event=>{
        if(event.target.matches('[data-catalog-picker]') && event.target.value!=='0'){
            const row=event.target.closest('[data-review-line]');
            const other=rows().find(r=>r!==row && r.querySelector('select').value===event.target.value);
            if(other){
                quantity(other).value=Number(quantity(other).value)+Number(quantity(row).value);
                const reason=row.querySelector('[name$=".ReplacementReason"]').value;
                if(reason)other.querySelector('[name$=".ReplacementReason"]').value=reason;
                // Keep unavailable source provenance when merging a replacement into an existing row.
                const source=row.querySelector('[name$=".OriginalProductId"]');
                const sourceOption=[...event.target.options].find(o=>o.value===source.value);
                if(sourceOption?.dataset.available==='false')other.querySelector('[name$=".OriginalProductId"]').value=source.value;
                row.remove();
            }
        }
        changed();
    });
    form.addEventListener('input',changed);
    form.addEventListener('change',changed);
    form.addEventListener('submit',()=>{clearTimeout(timer);revision++;});
    changed();
});
