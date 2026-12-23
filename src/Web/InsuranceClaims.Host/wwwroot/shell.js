// The mobile menu is a popover: the browser opens it, closes it on Escape or an outside tap, and
// gives focus back. This adds what a popover does not do by itself: while it is open the page behind
// it cannot be reached, and it closes when a link is followed or the screen becomes wide.
(() => {
    const drawer = () => document.querySelector('[data-drawer]');
    const isOpen = panel => panel !== null && panel.matches(':popover-open');
    const behind = value => document.querySelectorAll('[data-behind-drawer]').forEach(x => { x.inert = value; });
    const close = () => {
        const panel = drawer();
        if (isOpen(panel)) {
            panel.hidePopover();
        }
    };

    // Before it closes, so that focus can return to the button that opened it.
    document.addEventListener('beforetoggle', event => {
        if (event.target.matches?.('[data-drawer]') && event.newState === 'closed') {
            behind(false);
            event.target.removeAttribute('role');
            event.target.removeAttribute('aria-modal');
            event.target.removeAttribute('aria-label');
        }
    }, true);

    // After it has opened and taken focus.
    document.addEventListener('toggle', event => {
        if (event.target.matches?.('[data-drawer]') && event.newState === 'open') {
            behind(true);
            event.target.setAttribute('role', 'dialog');
            event.target.setAttribute('aria-modal', 'true');
            event.target.setAttribute('aria-label', event.target.dataset.label);
        }
    }, true);

    // A link to a part of the page does not move focus under Blazor's routing, so "skip to content"
    // moves it itself. Captured first, so the router leaves the click alone.
    document.addEventListener('click', event => {
        if (event.target.closest?.('.skip-link')) {
            event.preventDefault();
            document.getElementById('content')?.focus();
        }
    }, true);

    document.addEventListener('click', event => {
        if (event.target.closest?.('[data-drawer] a')) {
            close();
        }
        // The chosen section stays whole in the strip of tabs, which scrolls sideways on a phone.
        event.target.closest?.('.route-tabs > *')?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        const trigger = event.target.closest?.('[data-open-dialog]');
        if (trigger) {
            const dialog = document.getElementById(trigger.dataset.openDialog);
            if (dialog instanceof HTMLDialogElement && !dialog.open) dialog.showModal();
        }
        if (event.target.closest?.('[data-close-dialog]')) {
            event.target.closest('dialog')?.close();
        }
    });

    // The same width as the desktop layout in app.css.
    matchMedia('(min-width: 64rem)').addEventListener('change', event => {
        if (event.matches) {
            close();
        }
    });
})();
