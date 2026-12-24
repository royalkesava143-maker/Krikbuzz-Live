"use strict";
let installPrompt;
window.addEventListener("beforeinstallprompt", e => { e.preventDefault(); installPrompt = e; $("installApp").hidden = false; });
$("installApp").addEventListener("click", async () => { if (installPrompt) { await installPrompt.prompt(); installPrompt = null; $("installApp").hidden = true; } });
const workerReady = "serviceWorker" in navigator ? navigator.serviceWorker.register("/sw.js").then(() => navigator.serviceWorker.ready).catch(() => null) : Promise.resolve(null);
function pushMessage(text, error = false) { message("pushStatus", text, error); }
function decodeKey(key) { return Uint8Array.from(atob(key.replace(/-/g, "+").replace(/_/g, "/").padEnd(Math.ceil(key.length / 4) * 4, "=")), c => c.charCodeAt(0)); }
$("pushEnable").addEventListener("click", async () => {
    if (!state.user) return pushMessage("Sign in first.", true);
    if (!("Notification" in window) || !("PushManager" in window)) return pushMessage("Web Push is unavailable in this browser.", true);
    try {
        if (await Notification.requestPermission() !== "granted") return pushMessage("Notification permission not granted.", true);
        const reg = await workerReady;
        if (!reg) throw new Error("Service worker unavailable.");
        const { publicKey } = await api("/api/push/key");
        const sub = await reg.pushManager.getSubscription() || await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: decodeKey(publicKey) });
        const data = sub.toJSON();
        await api("/api/push/subscribe", { method: "POST", auth: true, body: { endpoint: data.endpoint, p256dh: data.keys.p256dh, auth: data.keys.auth } });
        pushMessage("Wicket alerts enabled for this browser. One browser per account.");
    } catch (e) { pushMessage(e.message, true); }
});
$("pushDisable").addEventListener("click", async () => {
    try {
        if (state.user) await api("/api/push/subscribe", { method: "DELETE", auth: true });
        const reg = await workerReady;
        const sub = await reg?.pushManager.getSubscription();
        if (sub) await sub.unsubscribe();
        pushMessage("Wicket alerts disabled on this browser.");
    } catch (e) { pushMessage(e.message, true); }
});
const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
$("voiceAsk").addEventListener("click", () => {
    if (!state.user || !state.connected) return message("voiceStatus", "Sign in and connect first.", true);
    if (!Recognition) return message("voiceStatus", "Speech recognition unavailable. Type your question instead.", true);
    const recognition = new Recognition();
    recognition.lang = "en-IN";
    recognition.interimResults = false;
    recognition.maxAlternatives = 1;
    $("voiceAsk").disabled = true;
    recognition.onstart = () => message("voiceStatus", "Listening… Do not speak personal information.");
    recognition.onresult = e => { $("question").value = e.results[0][0].transcript.slice(0, 500); message("voiceStatus", "Review your question, then press Ask AI."); };
    recognition.onerror = e => message("voiceStatus", "Voice unavailable: " + e.error, true);
    recognition.onend = () => { $("voiceAsk").disabled = false; };
    try { recognition.start(); } catch (e) { $("voiceAsk").disabled = false; message("voiceStatus", e.message, true); }
});
