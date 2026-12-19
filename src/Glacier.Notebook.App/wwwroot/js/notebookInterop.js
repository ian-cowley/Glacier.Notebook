window.glacierNotebook = (() => {
    let shortcutHandler = null;

    const ALLOWED_ACCENT_VARS = new Set([
        "--accent-primary",
        "--accent-hover",
        "--accent-text",
        "--accent-subtle"
    ]);
    const SAFE_HEX_COLOR_RE = /^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$/;

    function setZoom(percent) {
        const clamped = Math.max(75, Math.min(175, Number(percent) || 100));
        document.documentElement.style.zoom = "";
        document.documentElement.style.setProperty("--gn-zoom", (clamped / 100).toString());
    }

    function applyAppearance(theme, fontSizePx, accentVars) {
        const root = document.documentElement;
        const resolvedTheme = theme === "light" ? "light" : "dark";
        root.setAttribute("data-theme", resolvedTheme);
        const size = Math.max(11, Math.min(20, Number(fontSizePx) || 14));
        root.style.setProperty("--gn-font-size", `${size}px`);

        if (accentVars && typeof accentVars === "object") {
            for (const varName of ALLOWED_ACCENT_VARS) {
                const value = accentVars[varName];
                if (typeof value === "string" && SAFE_HEX_COLOR_RE.test(value)) {
                    root.style.setProperty(varName, value);
                }
            }
        }
    }

    async function copyText(text) {
        if (!text) return false;
        try {
            if (navigator.clipboard && typeof navigator.clipboard.writeText === "function") {
                await navigator.clipboard.writeText(text);
                return true;
            }
        } catch {
        }
        return false;
    }

    function downloadTextFile(filename, content, mimeType) {
        const blob = new Blob([content || ""], { type: mimeType || "application/json;charset=utf-8" });
        const url = URL.createObjectURL(blob);
        const a = document.createElement("a");
        a.href = url;
        a.download = filename || "notebook.glnb";
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        setTimeout(() => URL.revokeObjectURL(url), 1000);
        return true;
    }

    function scrollToCell(cellId) {
        const el = document.getElementById(`cell-${cellId}`);
        if (el) {
            el.scrollIntoView({ behavior: "smooth", block: "center" });
        }
    }

    function triggerFileInput(elementId) {
        const el = document.getElementById(elementId);
        if (el && typeof el.click === "function") {
            el.click();
            return true;
        }
        return false;
    }

    function registerGlobalShortcuts(dotNetRef) {
        unregisterGlobalShortcuts();
        shortcutHandler = (e) => {
            if (!e || e.isTrusted !== true) return;
            if (!dotNetRef) return;
            const mod = e.ctrlKey || e.metaKey;
            const key = e.key || "";
            const tag = (e.target && e.target.tagName ? e.target.tagName.toLowerCase() : "");
            const isTyping = tag === "input" || tag === "textarea" || tag === "select";

            if (key === "F1" || (mod && (key === "?" || (e.shiftKey && key === "/"))) || (!isTyping && key === "?")) {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("OnGlobalShortcut", "toggle-help");
            } else if (e.shiftKey && key === "Enter") {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("OnGlobalShortcut", "run-cell-advance");
            } else if (mod && key === "Enter") {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("OnGlobalShortcut", "run-cell");
            } else if (e.altKey && key === "ArrowUp") {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("OnGlobalShortcut", "move-cell-up");
            } else if (e.altKey && key === "ArrowDown") {
                e.preventDefault();
                dotNetRef.invokeMethodAsync("OnGlobalShortcut", "move-cell-down");
            } else if (key === "Escape") {
                dotNetRef.invokeMethodAsync("OnGlobalShortcut", "escape");
            }
        };
        window.addEventListener("keydown", shortcutHandler, true);
    }

    function getCaretOffset(elementId) {
        const el = document.getElementById(elementId);
        if (!el || typeof el.selectionStart !== "number") return 0;
        return el.selectionStart;
    }

    function setEditorValueAndCaret(elementId, value, caretOffset) {
        const el = document.getElementById(elementId);
        if (!el) return false;
        el.value = value || "";
        const pos = Math.max(0, Math.min(el.value.length, Number(caretOffset) || 0));
        el.focus();
        el.setSelectionRange(pos, pos);
        return true;
    }

    function unregisterGlobalShortcuts() {
        if (shortcutHandler) {
            window.removeEventListener("keydown", shortcutHandler, true);
            shortcutHandler = null;
        }
    }

    return {
        setZoom,
        applyAppearance,
        copyText,
        downloadTextFile,
        scrollToCell,
        triggerFileInput,
        getCaretOffset,
        setEditorValueAndCaret,
        registerGlobalShortcuts,
        unregisterGlobalShortcuts
    };
})();
