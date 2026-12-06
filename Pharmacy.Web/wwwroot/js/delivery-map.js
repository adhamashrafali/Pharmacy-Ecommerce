"use strict";

(() => {
    const cairo = [30.0444, 31.2357];
    const arabic = document.documentElement.lang === "ar";
    const t = (ar, en) => arabic ? ar : en;
    const parse = value => value == null || String(value).trim() === "" ? NaN : Number(value);
    const valid = (lat, lng) => Number.isFinite(lat) && Number.isFinite(lng) &&
        lat >= -90 && lat <= 90 && lng >= -180 && lng <= 180;

    document.querySelectorAll("[data-delivery-map]").forEach(root => {
        if (root.dataset.initialized) return;
        root.dataset.initialized = "true";
        const editable = root.dataset.editable === "true";
        const canvas = root.querySelector("[data-map-canvas]");
        const status = root.querySelector("[data-map-status]");
        const warning = root.querySelector("[data-map-warning]");
        const latitude = root.querySelector("[data-latitude-input]");
        const longitude = root.querySelector("[data-longitude-input]");
        const directions = root.querySelector("[data-directions]");
        const locate = root.querySelector("[data-locate]");
        const selector = document.getElementById(root.dataset.addressSelector || "");
        const editAddress = root.querySelector("[data-edit-address]");
        let map, marker;
        let revision = 0;

        function showLocation(lat, lng, writeInputs = false, recenter = true) {
            revision++;
            const hasLocation = valid(lat, lng);
            if (writeInputs && latitude && longitude && hasLocation) {
                warning.textContent = "";
                latitude.value = lat.toFixed(6);
                longitude.value = lng.toFixed(6);
                latitude.setCustomValidity("");
                longitude.setCustomValidity("");
            }
            if (directions) directions.hidden = !hasLocation;
            if (hasLocation) {
                const position = [lat, lng];
                if (directions) directions.href = "https://www.google.com/maps/dir/?api=1&destination=" +
                    encodeURIComponent(lat.toFixed(6) + "," + lng.toFixed(6));
                status.textContent = t("تم تحديد موقع التوصيل على الخريطة.", "Delivery location selected on the map.");
                if (map) {
                    if (marker) marker.setLatLng(position);
                    else {
                        marker = L.marker(position, {
                            draggable: editable,
                            autoPan: editable,
                            title: t("موقع التوصيل", "Delivery location"),
                            alt: t("علامة موقع التوصيل", "Delivery location pin")
                        }).addTo(map);
                        if (editable) marker.on("dragend", () => {
                            const point = marker.getLatLng().wrap();
                            showLocation(Math.max(-90, Math.min(90, point.lat)), point.lng, true, false);
                        });
                    }
                    if (recenter) map.setView(position, 15);
                }
            } else {
                if (directions) directions.removeAttribute("href");
                if (marker && map) { map.removeLayer(marker); marker = null; }
                if (map && recenter) map.setView(cairo, 12);
                const message = editable
                    ? t("القاهرة — اختر موقع التوصيل على الخريطة.", "Cairo — choose your delivery location on the map.")
                    : t("لا يوجد موقع محفوظ لهذا العنوان. تعرض الخريطة القاهرة فقط.", "No location saved for this address. Showing Cairo only.");
                status.textContent = message;
            }
        }

        if (window.L) {
            map = L.map(canvas, { scrollWheelZoom: false, worldCopyJump: true }).setView(cairo, 12);
            // Browser caching and Referer are preserved; no prefetch/offline tile downloads.
            L.tileLayer("https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
                maxZoom: 19,
                attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap contributors</a>'
            }).on("tileerror", () => {
                warning.textContent = t("تعذر تحميل بعض أجزاء الخريطة. تحقق من الإنترنت وأعد تحميل الصفحة.",
                    "Some map tiles could not load. Check your connection and reload the page.");
            }).addTo(map);
            if (editable) map.on("click", event => {
                const point = event.latlng.wrap();
                showLocation(Math.max(-90, Math.min(90, point.lat)), point.lng, true, false);
            });
            if (window.ResizeObserver) {
                const observer = new ResizeObserver(() => map.invalidateSize({ pan: false }));
                observer.observe(canvas);
            }
        } else {
            warning.textContent = t("تعذر تحميل الخريطة. أعد تحميل الصفحة للمحاولة مجدداً.",
                "The map could not load. Reload the page to try again.");
        }

        function syncInputs() {
            const lat = parse(latitude.value), lng = parse(longitude.value);
            const paired = valid(lat, lng);
            const message = paired ? "" : t("اختر موقعاً صالحاً على الخريطة.", "Choose a valid location on the map.");
            latitude.setCustomValidity(message);
            longitude.setCustomValidity(message);
            showLocation(lat, lng);
        }
        if (editable && latitude && longitude) {
            root.closest('form')?.addEventListener('submit', event => {
                if (!valid(parse(latitude.value), parse(longitude.value))) {
                    event.preventDefault();
                    warning.textContent = t("حدد موقع التوصيل على الخريطة قبل الحفظ.", "Select your delivery location on the map before saving.");
                    canvas.scrollIntoView({block:'center'});
                }
            });
            latitude.addEventListener("input", syncInputs);
            longitude.addEventListener("input", syncInputs);
            showLocation(parse(latitude.value), parse(longitude.value));
        } else {
            showLocation(parse(root.dataset.latitude), parse(root.dataset.longitude));
        }

        function selectAddress() {
            const option = selector.selectedOptions[0];
            showLocation(parse(option?.dataset.latitude), parse(option?.dataset.longitude));
            if (editAddress) {
                const selected = /^[1-9][0-9]*$/.test(selector.value);
                editAddress.hidden = !selected;
                if (selected) editAddress.href = "/Account/Address/" + encodeURIComponent(selector.value) + "?returnUrl=%2FCheckout";
                else editAddress.removeAttribute("href");
            }
        }
        if (selector) {
            selector.addEventListener("change", selectAddress);
            selectAddress();
        }

        if (locate) locate.addEventListener("click", () => {
            if (!window.isSecureContext || !navigator.geolocation) {
                status.textContent = t("تحديد الموقع يحتاج HTTPS أو localhost ومتصفحاً يدعم الموقع. اختر النقطة يدوياً.",
                    "Location requires HTTPS or localhost and a supported browser. Choose a point manually.");
                return;
            }
            locate.disabled = true;
            const requestedRevision = revision;
            status.textContent = t("جارٍ تحديد موقعك…", "Finding your location…");
            navigator.geolocation.getCurrentPosition(position => {
                locate.disabled = false;
                // Do not overwrite a newer manual selection while permission/GPS was pending.
                if (revision !== requestedRevision) return;
                const { latitude: lat, longitude: lng } = position.coords;
                if (valid(lat, lng)) showLocation(lat, lng, true);
                else status.textContent = t("تعذر تحديد الموقع. اختر النقطة يدوياً.", "Location unavailable. Choose a point manually.");
            }, error => {
                locate.disabled = false;
                if (revision !== requestedRevision) return;
                status.textContent = error.code === 1
                    ? t("لم يُسمح بالوصول للموقع. اختر النقطة يدوياً.", "Location permission was denied. Choose a point manually.")
                    : error.code === 3
                        ? t("انتهت مهلة تحديد الموقع. حاول مجدداً أو اختر النقطة يدوياً.", "Location request timed out. Retry or choose a point manually.")
                        : t("تعذر تحديد الموقع. حاول مجدداً أو اختر النقطة يدوياً.", "Location unavailable. Retry or choose a point manually.");
            }, { enableHighAccuracy: true, timeout: 10000, maximumAge: 60000 });
        });
    });
})();
