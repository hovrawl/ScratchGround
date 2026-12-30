// The browser Designer's own module: file pickers, downloads and browser storage. Called from C# (WebFiles.cs).
// Nothing here runs by itself.

// Files opened or saved through the File System Access pickers (Chrome and Edge), by name, so Save can write back to
// the same file. Other browsers open through <input type="file"> and save as a download.
const handles = new Map();
let persistAsked = false;

export async function openFile(accept) {
    if (window.showOpenFilePicker) {
        let handle;
        try {
            [handle] = await window.showOpenFilePicker({
                types: [{ description: "ScratchGround scene", accept: { "application/json": [".json"] } }],
                excludeAcceptAllOption: false
            });
        } catch (error) {
            if (error.name === "AbortError") return "";
            throw error;
        }
        const file = await handle.getFile();
        handles.set(file.name, handle);
        return JSON.stringify({ Name: file.name, Text: await file.text() });
    }

    return await new Promise(resolve => {
        const input = document.createElement("input");
        input.type = "file";
        input.accept = accept;
        input.hidden = true;
        document.body.append(input);
        const done = value => { input.remove(); resolve(value); };
        input.addEventListener("cancel", () => done(""));
        input.addEventListener("change", async () => {
            const file = input.files && input.files[0];
            done(file ? JSON.stringify({ Name: file.name, Text: await file.text() }) : "");
        });
        input.click();
    });
}

export async function saveFile(name, text, pickNewFile) {
    let handle = pickNewFile ? null : handles.get(name);
    if (!handle && window.showSaveFilePicker) {
        try {
            handle = await window.showSaveFilePicker({
                suggestedName: name,
                types: [{ description: "ScratchGround scene", accept: { "application/json": [".json"] } }]
            });
        } catch (error) {
            if (error.name === "AbortError") return "";
            throw error;
        }
    }

    if (handle) {
        const writable = await handle.createWritable();
        await writable.write(text);
        await writable.close();
        handles.set(handle.name, handle);
        return handle.name;
    }

    download(name, text);
    return name;
}

export function download(name, text) {
    const url = URL.createObjectURL(new Blob([text], { type: "application/octet-stream" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    link.hidden = true;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 10000);
}

export function isApple() {
    const platform = navigator.userAgentData?.platform ?? navigator.platform ?? "";
    return /mac|iphone|ipad|ipod/i.test(platform) || (/Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints > 1);
}

// True when the page's main pointer is a finger (an iPad or phone), so the Designer starts with touch-sized controls.
export function isTouchFirst() {
    return window.matchMedia?.("(pointer: coarse)").matches ?? false;
}

// The chosen theme ("System", "Light" or "Dark"), which theme.js keeps and puts on the page.
export function themeGet() {
    return globalThis.designerTheme.get();
}

export function themeSet(choice) {
    globalThis.designerTheme.set(choice);
}

// Browser storage: one IndexedDB store of string values.
let database;
function db() {
    database ??= new Promise((resolve, reject) => {
        const request = indexedDB.open("scratchground-designer", 1);
        request.onupgradeneeded = () => request.result.createObjectStore("values");
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
    return database;
}

async function run(mode, work) {
    const store = (await db()).transaction("values", mode).objectStore("values");
    return await new Promise((resolve, reject) => {
        const request = work(store);
        request.onsuccess = () => resolve(request.result);
        request.onerror = () => reject(request.error);
    });
}

export async function storeGet(key) {
    return (await run("readonly", store => store.get(key))) ?? "";
}

export async function storePut(key, value) {
    if (!persistAsked) {
        persistAsked = true;
        navigator.storage?.persist?.().catch(() => {});
    }
    await run("readwrite", store => store.put(value, key));
}

export async function storeDelete(key) {
    await run("readwrite", store => store.delete(key));
}
