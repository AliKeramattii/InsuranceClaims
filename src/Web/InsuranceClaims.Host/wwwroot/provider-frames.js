const listeners = new Map();

export function detach(container) {
    listeners.get(container)?.();
    listeners.delete(container);
}

export function captcha(container, action, callback) {
    const url = document.querySelector('meta[name="ic-captcha"]')?.content;
    if (!url) return false;
    detach(container);
    const frame = document.createElement("iframe");
    frame.title = "بررسی امنیتی";
    frame.style.cssText = "width:100%;height:9rem;border:0";
    frame.sandbox = "allow-scripts allow-same-origin";
    frame.referrerPolicy = "no-referrer";
    container.replaceChildren(frame);
    attach(frame, url, action, callback, container);
    return true;
}

export function attach(frame, url, action, callback, container = frame) {
    const origin = new URL(url).origin;
    if (origin === location.origin || !origin.startsWith("https://")) return callback.invokeMethodAsync("Unavailable");
    const timeout = setTimeout(() => callback.invokeMethodAsync("Unavailable"), 15000);
    const receive = event => {
        if (event.source !== frame.contentWindow || event.origin !== origin || event.data?.action !== action) return;
        const { type, token, latitude, longitude } = event.data;
        if (type === "ready") clearTimeout(timeout);
        if (type === "error") callback.invokeMethodAsync("Unavailable");
        if (action === "map" && type === "pick" && Number.isFinite(latitude) && Number.isFinite(longitude))
            callback.invokeMethodAsync("Pick", latitude, longitude);
        if (action !== "map" && type === "proof" && typeof token === "string" && token.length > 0 && token.length <= 4096) {
            detach(container);
            callback.invokeMethodAsync("Receive", token);
        }
    };
    window.addEventListener("message", receive);
    listeners.set(container, () => { clearTimeout(timeout); window.removeEventListener("message", receive); });
    frame.src = origin + "/#" + action;
}
