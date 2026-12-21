// Deploy on a dedicated origin with the approved Neshan Web SDK and domain-restricted public web key.
(async () => {
    const { appOrigin, mapKey } = await (await fetch("./settings.json", { cache: "no-store" })).json();
    if (location.hash !== "#map" || window.parent === window || new URL(appOrigin).origin !== appOrigin
        || appOrigin === location.origin || !appOrigin.startsWith("https://")) return;
    const send = (type, fields) => window.parent.postMessage({ action: "map", type, ...fields }, appOrigin);
    try {
        const sdk = window.nmp_mapboxgl;
        const map = new sdk.Map({ container: "map", mapKey, mapType: sdk.Map.mapTypes.neshanVector,
            center: [51.389, 35.6892], zoom: 11 });
        let marker;
        map.on("load", () => send("ready"));
        map.on("error", () => send("error"));
        map.on("click", ({ lngLat }) => {
            marker?.remove();
            marker = new sdk.Marker().setLngLat(lngLat).addTo(map);
            send("pick", { latitude: lngLat.lat, longitude: lngLat.lng });
        });
    } catch { send("error"); }
})();
