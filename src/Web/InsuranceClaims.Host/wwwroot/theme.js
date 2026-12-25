// The appearance the person chose for this browser: 'light', 'dark', or the device's own when nothing is
// kept. Loaded in the head, before anything is drawn, so a dark page does not flash white. The choice
// stays in this browser; it is not sent anywhere.
(() => {
    const key = 'ic-theme';
    const root = document.documentElement;
    const known = value => value === 'light' || value === 'dark';
    const read = () => {
        try {
            const value = localStorage.getItem(key);
            return known(value) ? value : 'system';
        } catch {
            return 'system'; // Storage may be closed to the page; the device decides then.
        }
    };
    const apply = value => {
        if (known(value)) {
            root.dataset.theme = value;
        } else {
            delete root.dataset.theme;
        }
    };

    window.icTheme = {
        get: read,
        set: value => {
            apply(value);
            try {
                if (known(value)) {
                    localStorage.setItem(key, value);
                } else {
                    localStorage.removeItem(key);
                }
            } catch {
                // It still holds until the page is left.
            }
        },
    };

    apply(read());
    // Another tab of the same browser changed it.
    addEventListener('storage', event => {
        if (event.key === key) {
            apply(read());
        }
    });
})();
