// Applies the saved (or system) colour theme before the page paints, to avoid a flash.
// Loaded in <head> because the Content-Security-Policy blocks inline scripts.
(function () {
    try {
        var saved = localStorage.getItem('fe-theme');
        var theme = saved || (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
        document.documentElement.setAttribute('data-bs-theme', theme);
    } catch (e) { /* storage blocked — keep the default light theme */ }
})();
