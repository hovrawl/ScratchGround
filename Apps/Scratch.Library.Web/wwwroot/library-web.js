// The library page's own module: the file picker, image decoding and browser storage. Called from C#
// (WebLibraryPlatform.cs). Nothing here runs by itself.

const toBase64 = bytes => {
    let binary = "";
    for (let i = 0; i < bytes.length; i += 0x8000) binary += String.fromCharCode(...bytes.subarray(i, i + 0x8000));
    return btoa(binary);
};
const fromBase64 = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));

// Asks for one file. Resolves to JSON {"Name": ..., "Base64": ...}, or "" when the person cancels.
export function pickFile(accept) {
    return new Promise(resolve => {
        const input = document.createElement("input");
        input.type = "file";
        input.accept = accept;
        input.hidden = true;
        document.body.append(input);
        const done = value => { input.remove(); resolve(value); };
        input.addEventListener("cancel", () => done(""));
        input.addEventListener("change", async () => {
            const file = input.files && input.files[0];
            if (!file) return done("");
            done(JSON.stringify({ Name: file.name, Base64: toBase64(new Uint8Array(await file.arrayBuffer())) }));
        });
        input.click();
    });
}

// Decodes an image with the browser's own decoder, scaled down to at most maxHeight pixels tall. Resolves to JSON
// {"Width", "Height", "Rgba"} with straight RGBA pixels, or "" when the browser can't read it.
export async function decodeImage(base64, maxHeight) {
    try {
        const bitmap = await createImageBitmap(new Blob([fromBase64(base64)]));
        const scale = Math.min(1, maxHeight / bitmap.height);
        const width = Math.max(1, Math.round(bitmap.width * scale));
        const height = Math.max(1, Math.round(bitmap.height * scale));
        const canvas = new OffscreenCanvas(width, height);
        const context = canvas.getContext("2d");
        context.drawImage(bitmap, 0, 0, width, height);
        bitmap.close();
        const data = context.getImageData(0, 0, width, height).data;
        return JSON.stringify({ Width: width, Height: height, Rgba: toBase64(new Uint8Array(data.buffer)) });
    } catch {
        return "";
    }
}

// True when the page's main pointer is a finger (a phone or tablet), so controls start at touch size.
export function isTouchFirst() {
    return window.matchMedia?.("(pointer: coarse)").matches ?? false;
}

// Browser storage: one IndexedDB store of string values, separate from the Designer's.
let database;
let persistAsked = false;
function db() {
    database ??= new Promise((resolve, reject) => {
        const request = indexedDB.open("scratch-library", 1);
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

// Saves a file the app made as a download.
export function download(name, base64) {
    const url = URL.createObjectURL(new Blob([fromBase64(base64)], { type: "application/epub+zip" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    link.hidden = true;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 30000);
}

// Opens a web address in a new tab; called while handling a tap, so the browser allows it.
export function openLink(url) {
    window.open(url, "_blank", "noopener,noreferrer");
}
