const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const vm = require("node:vm");
const path = require("node:path");
const source = fs.readFileSync(path.join(__dirname, "../wwwroot/js/delivery-map.js"), "utf8");

function element(value = "") {
    return {
        value, dataset: {}, hidden: false, disabled: false, textContent: "", handlers: {},
        addEventListener(name, fn) { this.handlers[name] = fn; },
        setCustomValidity(message) { this.validationMessage = message; },
        removeAttribute(name) { delete this[name]; }
    };
}
function setup({ editable = true, lat = "", lng = "", leaflet = true, checkout = false, secure = true, directions = true } = {}) {
    const elements = Object.fromEntries(["map-canvas", "map-status", "map-warning", "directions"].map(key => [key, element()]));
    if (!directions) delete elements.directions;
    if (editable) {
        elements["latitude-input"] = element(lat);
        elements["longitude-input"] = element(lng);
        elements.locate = element();
    } else elements["coordinate-display"] = element();
    if (checkout) elements["edit-address"] = element();
    const selector = element("1");
    selector.selectedOptions = [{ dataset: { latitude: lat, longitude: lng } }];
    const form = element();
    elements["map-canvas"].scrollIntoView = () => {};
    const root = {
        closest() { return form; },
        dataset: { editable: String(editable), latitude: lat, longitude: lng, addressSelector: checkout ? "AddressId" : "" },
        querySelector(query) { return elements[query.slice(6, -1)] || null; }
    };
    const map = {
        handlers: {}, view: null,
        setView(position, zoom) { this.view = [position, zoom]; return this; },
        on(event, handler) { this.handlers[event] = handler; return this; },
        removeLayer(marker) { marker.removed = true; },
        invalidateSize() {}
    };
    const markers = [];
    const tile = { handlers: {}, on(event, handler) { this.handlers[event] = handler; return this; }, addTo() { return this; } };
    const L = {
        map() { return map; },
        tileLayer(url, options) { tile.url = url; tile.options = options; return tile; },
        marker(position, options) {
            const marker = {
                position, options, handlers: {},
                setLatLng(value) { this.position = value; },
                getLatLng() { return { wrap: () => ({ lat: this.position[0], lng: this.position[1] }) }; },
                on(event, handler) { this.handlers[event] = handler; },
                addTo() { return this; }
            };
            markers.push(marker);
            return marker;
        }
    };
    const gps = {};
    vm.runInNewContext(source, {
        document: { documentElement: { lang: "en" }, querySelectorAll: () => [root], getElementById: id => id ? selector : null },
        window: { L: leaflet ? L : undefined, isSecureContext: secure }, L,
        navigator: { geolocation: { getCurrentPosition(success, error, options) { Object.assign(gps, { success, error, options }); } } }
    });
    return { elements, map, markers, tile, selector, gps, form };
}

test("Cairo is a view default, not a fabricated saved address", () => {
    const { map, elements, tile } = setup();
    assert.equal(map.view[0][0], 30.0444);
    assert.equal(map.view[0][1], 31.2357);
    assert.equal(elements["latitude-input"].value, "");
    assert.equal(elements.directions.hidden, true);
    assert.equal(tile.url, "https://tile.openstreetmap.org/{z}/{x}/{y}.png");
    assert.match(tile.options.attribution, /OpenStreetMap contributors/);
});
test("click and drag populate six-decimal coordinate fields and directions", () => {
    const { map, markers, elements } = setup();
    map.handlers.click({ latlng: { wrap: () => ({ lat: 30.1234567, lng: 31.3456789 }) } });
    assert.equal(elements["latitude-input"].value, "30.123457");
    assert.equal(elements["longitude-input"].value, "31.345679");
    assert.equal(markers[0].options.draggable, true);
    markers[0].position = [30.2, 31.3];
    markers[0].handlers.dragend();
    assert.equal(elements["latitude-input"].value, "30.200000");
    assert.match(elements.directions.href, /destination=30.200000%2C31.300000$/);
});
test("manual coordinates update marker; invalid values hide directions", () => {
    const { elements, markers } = setup({ lat: "0", lng: "0" });
    assert.equal(elements.directions.hidden, false);
    elements["latitude-input"].value = "30.5";
    elements["longitude-input"].value = "31.5";
    elements["latitude-input"].handlers.input();
    assert.equal(markers[0].position[0], 30.5);
    elements["latitude-input"].value = "91";
    elements["latitude-input"].handlers.input();
    assert.equal(elements.directions.hidden, true);
});
test("readonly saved pin cannot be dragged or changed by clicking", () => {
    const { map, markers } = setup({ editable: false, lat: "30", lng: "31" });
    assert.equal(markers[0].options.draggable, false);
    assert.equal(map.handlers.click, undefined);
});
test("checkout selection replaces coordinates and edit link, including empty addresses", () => {
    const { selector, elements, markers } = setup({ editable: false, checkout: true, lat: "30", lng: "31" });
    selector.value = "2";
    selector.selectedOptions = [{ dataset: { latitude: "30.9", longitude: "31.9" } }];
    selector.handlers.change();
    assert.equal(markers[0].position[0], 30.9);
    assert.match(elements["edit-address"].href, /Address\/2\?returnUrl=%2FCheckout$/);
    selector.value = "0";
    selector.selectedOptions = [{ dataset: {} }];
    selector.handlers.change();
    assert.equal(elements.directions.hidden, true);
    assert.equal(elements["edit-address"].hidden, true);
});
test("geolocation runs only on demand, fills coordinates, and reenables button", () => {
    const { elements, gps } = setup();
    assert.equal(gps.success, undefined);
    elements.locate.handlers.click();
    assert.equal(elements.locate.disabled, true);
    gps.success({ coords: { latitude: 30.1, longitude: 31.2 } });
    assert.equal(elements["latitude-input"].value, "30.100000");
    assert.equal(elements.locate.disabled, false);
    assert.equal(gps.options.timeout, 10000);
});
test("geolocation failures preserve saved coordinates and explain fallback", () => {
    const { elements, gps } = setup({ lat: "30", lng: "31" });
    for (const code of [1, 2, 3]) {
        elements.locate.handlers.click();
        gps.error({ code });
        assert.equal(elements.locate.disabled, false);
        assert.equal(elements["latitude-input"].value, "30");
        assert.match(elements["map-status"].textContent, /manually/);
    }
});
test("late geolocation cannot overwrite a newer manual pin", () => {
    const { elements, gps, map } = setup();
    elements.locate.handlers.click();
    map.handlers.click({ latlng: { wrap: () => ({ lat: 30.6, lng: 31.6 }) } });
    gps.success({ coords: { latitude: 30.1, longitude: 31.2 } });
    assert.equal(elements["latitude-input"].value, "30.600000");
});
test("missing Leaflet and insecure geolocation keep manual fields usable", () => {
    const { elements, gps } = setup({ leaflet: false, secure: false });
    assert.match(elements["map-warning"].textContent, /Reload/);
    elements.locate.handlers.click();
    assert.match(elements["map-status"].textContent, /HTTPS/);
    assert.equal(gps.success, undefined);
});
test("tile failure reports a warning without discarding the selected pin", () => {
    const { elements, tile } = setup({ lat: "30", lng: "31" });
    tile.handlers.tileerror();
    assert.match(elements["map-warning"].textContent, /connection/);
    assert.equal(elements["latitude-input"].value, "30");
});


test("customer maps update hidden values without a directions button or GPS text", () => {
    const { elements, map, gps } = setup({ directions: false });
    map.handlers.click({ latlng: { wrap: () => ({ lat: 30.123456, lng: 31.654321 }) } });
    assert.equal(elements["latitude-input"].value, "30.123456");
    assert.equal(elements["longitude-input"].value, "31.654321");
    assert.doesNotMatch(elements["map-status"].textContent, /30\.123456|31\.654321/);
    elements.locate.handlers.click();
    gps.success({ coords: { latitude: 30.2, longitude: 31.3 } });
    assert.equal(elements["latitude-input"].value, "30.200000");
    assert.doesNotMatch(elements["map-status"].textContent, /30\.200000|31\.300000/);
});

test("submitting an address requires an explicit valid pin", () => {
    const { form, map, elements } = setup();
    let prevented = false;
    form.handlers.submit({ preventDefault() { prevented = true; } });
    assert.equal(prevented, true);
    assert.equal(elements["map-warning"].hidden, false);
    map.handlers.click({ latlng: { wrap: () => ({ lat: 30, lng: 31 }) } });
    prevented = false;
    form.handlers.submit({ preventDefault() { prevented = true; } });
    assert.equal(prevented, false);
});
