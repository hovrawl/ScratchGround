// The page's light or dark theme: the choice made in the Designer, kept in localStorage, or the system's. A plain
// script in the page's head, so the page has its colours before anything is drawn. It puts "light" or "dark" on the
// root element (data-theme), which app.css reads for the page and its dialogs; the Designer's own canvas works its
// theme out from the same choice.
(() => {
    const key = "scratchground-designer-theme";
    const dark = window.matchMedia("(prefers-color-scheme: dark)");
    let choice = "System";
    try { choice = localStorage.getItem(key) ?? "System"; } catch { /* storage is off: follow the system */ }

    function apply() {
        const isDark = choice === "Dark" || (choice !== "Light" && dark.matches);
        document.documentElement.dataset.theme = isDark ? "dark" : "light";
        document.querySelector('meta[name="theme-color"]')?.setAttribute("content", isDark ? "#0e121b" : "#f4f6fa");
    }

    dark.addEventListener("change", apply);
    apply();
    globalThis.designerTheme = {
        get: () => choice,
        set(value) {
            choice = value;
            try { localStorage.setItem(key, value); } catch { /* it lasts until the page closes */ }
            apply();
        }
    };
})();
