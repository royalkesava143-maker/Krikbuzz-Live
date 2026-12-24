const CACHE = "krikbuzz-shell-v2";
const SHELL = ["/", "/styles.css", "/app.js", "/bonus.js", "/manifest.webmanifest", "/icon-192.png", "/icon-512.png"];
self.addEventListener("install", e => e.waitUntil(caches.open(CACHE).then(c => c.addAll(SHELL)).then(() => self.skipWaiting())));
self.addEventListener("activate", e => e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith("krikbuzz-shell-") && k !== CACHE).map(k => caches.delete(k)))).then(() => self.clients.claim())));
self.addEventListener("fetch", e => {
    const url = new URL(e.request.url);
    if (e.request.method !== "GET" || url.origin !== self.location.origin || (!SHELL.includes(url.pathname) && e.request.mode !== "navigate")) return;
    if (url.pathname.startsWith("/api/") || url.pathname === "/ws") return;
    e.respondWith(fetch(e.request).catch(async () => (await caches.match(e.request.mode === "navigate" ? "/" : url.pathname)) || Response.error()));
});
self.addEventListener("push", e => {
    let data = {};
    try { data = e.data?.json() || {}; } catch {}
    e.waitUntil(self.registration.showNotification(data.title || "Krikbuzz Live", { body: data.body || "Match update", tag: data.tag || "match-update", icon: "/icon-192.png" }));
});
self.addEventListener("notificationclick", e => { e.notification.close(); e.waitUntil(self.clients.openWindow("/")); });
