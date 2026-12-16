// Caution! Be sure you understand the caveats before publishing an application with
// offline support. See https://aka.ms/blazor-offline-considerations

self.importScripts('./service-worker-assets.js');
self.addEventListener('install', event => event.waitUntil(onInstall(event)));
self.addEventListener('activate', event => event.waitUntil(onActivate(event)));
self.addEventListener('fetch', event => event.respondWith(onFetch(event)));

const cacheNamePrefix = 'offline-cache-';
const cacheName = `${cacheNamePrefix}${self.assetsManifest.version}`;
const offlineAssetsInclude = [ /\.dll$/, /\.pdb$/, /\.wasm/, /\.js$/, /\.json$/, /\.css$/, /\.woff$/, /\.png$/, /\.jpe?g$/, /\.gif$/, /\.ico$/, /\.blat$/, /\.dat$/, /\.webmanifest$/, /^images\/branding\/pixel-lup\.svg$/, /^fonts\/arcade\/PressStart2P-Regular\.ttf$/ ];
const offlineAssetsExclude = [ /^service-worker\.js$/, /^appsettings\.Development\.json$/ ];
const pixelLogoPath = 'images/branding/pixel-lup.svg';
const animatedPixelLogoUrl = pixelLogoPath + '?v=2';

// Replace with your base path if you are hosting on a subfolder. Ensure there is a trailing '/'.
const base = "/";
const baseUrl = new URL(base, self.origin);
const manifestUrlList = self.assetsManifest.assets.map(asset => new URL(asset.url, baseUrl).href);
const offlinePage = 'offline/index.html';
const offlinePageAssets = [
    offlinePage,
    'offline/offline.css',
    'offline/retry.js',
    pixelLogoPath,
    'images/characters/lupp/reactions/explaining.webp',
    'images/characters/gummianden/reactions/pair-debugging.webp',
    'images/characters/whale/reactions/help.webp',
    'images/characters/beaver/reactions/help.webp'
];

function isRouletteRuntimeAsset(url) {
    return url.origin === baseUrl.origin && (
        url.pathname === '/js/group-roulette-show.js'
        || url.pathname === '/audio/roulette/announcer-v1/manifest.json'
        || url.pathname === '/audio/roulette/cues-v1/manifest.json'
    );
}

function isAuthRuntimeAsset(url) {
    return url.origin === baseUrl.origin && url.pathname === '/js/auth-storage.js';
}

function isScopedStylesheet(url) {
    return url.origin === baseUrl.origin && url.pathname === '/Mercantec.Tech.Web.styles.css';
}

function isAvatarRuntimeAsset(url) {
    return url.origin === baseUrl.origin && url.pathname.startsWith('/assets/avatars/');
}

function isCharacterMediaAsset(url) {
    return url.origin === baseUrl.origin && url.pathname.startsWith('/images/characters/');
}

function isAvatarRuntimeModule(url) {
    return url.origin === baseUrl.origin && (url.pathname === '/js/lup-avatars.js' || url.pathname === '/js/avatar-layer-preview.js');
}

function isEditorRuntimeAsset(url) {
    return url.origin === baseUrl.origin && (
        url.pathname === '/notion-editor/editor.js'
        || url.pathname === '/notion-editor/editor.css'
        || url.pathname === '/notion-editor/videnstjek.js'
    );
}

async function onInstall(event) {
    console.info('Service worker: Install', cacheName);
    // Activate updated SW immediately so routes like /lectio appear without hard-reset.
    self.skipWaiting();

    // Integrity på cache.addAll fejler bag Cloudflare, fordi de serverede WASM-bytes
    // ikke matcher manifest-hashen. App-loaderen validerer stadig selv. Ét mismatch
    // må ikke afvise hele installationen.
    const assets = self.assetsManifest.assets
        .filter(asset => !offlinePageAssets.includes(asset.url))
        .filter(asset => offlineAssetsInclude.some(pattern => pattern.test(asset.url)))
        .filter(asset => !offlineAssetsExclude.some(pattern => pattern.test(asset.url)))
        // Image editing is optional. Never download its model/WASM on every visit.
        .filter(asset => !new URL(asset.url, baseUrl).pathname.startsWith('/image-tools/'))
        // The editor is loaded on demand. Do not delay worker activation by
        // downloading its diagrams, drawing fonts and lazy chunks at every release.
        .filter(asset => !new URL(asset.url, baseUrl).pathname.startsWith('/notion-editor/'))
        // Avatar sheets, audio and world sprites are optional; fetch them only when used.
        .filter(asset => !isAvatarRuntimeAsset(new URL(asset.url, baseUrl)))
        // Character galleries and downloadable originals load only when opened.
        // Do not download the entire PNG/GIF collection during app installation.
        .filter(asset => !isCharacterMediaAsset(new URL(asset.url, baseUrl)))
        // Runtime modules and scoped CSS must follow the deployed app. The
        // manifest's bare CSS URL cannot substitute for a versioned stylesheet.
        .filter(asset => {
            const url = new URL(asset.url, baseUrl);
            return !isRouletteRuntimeAsset(url) && !isAuthRuntimeAsset(url) && !isAvatarRuntimeModule(url) && !isScopedStylesheet(url);
        });
    const cache = await caches.open(cacheName);
    // Keep the fallback complete before activating this version of the worker.
    await Promise.all(offlinePageAssets.map(async path => {
        const url = path === pixelLogoPath ? animatedPixelLogoUrl : path;
        const response = await fetch(url, { cache: 'no-cache' });
        if (!response.ok) throw new Error(`Could not cache offline page asset: ${path}`);
        if (url !== path) await cache.put(url, response.clone());
        await cache.put(path, response);
    }));
    await Promise.all(assets.map(async (asset) => {
        try {
            const response = await fetch(asset.url, { cache: 'no-cache' });
            if (response.ok) await cache.put(asset.url, response);
        } catch (err) {
            console.warn('Service worker: skipped', asset.url, err);
        }
    }));
}

async function onActivate(event) {
    console.info('Service worker: Activate', cacheName);
    await self.clients.claim();

    const cacheKeys = await caches.keys();
    await Promise.all(cacheKeys
        .filter(key => key.startsWith(cacheNamePrefix) && key !== cacheName)
        .map(key => caches.delete(key)));
}

async function onFetch(event) {
    const url = new URL(event.request.url);

    if (event.request.method === 'GET' && (isRouletteRuntimeAsset(url) || isAuthRuntimeAsset(url) || isEditorRuntimeAsset(url) || isAvatarRuntimeModule(url) || isScopedStylesheet(url))) {
        let cache;
        try { cache = await caches.open(cacheName); } catch { }
        try {
            const response = await fetch(new Request(event.request, { cache: 'no-cache' }));
            if (response.ok && cache) {
                try { await cache.put(event.request, response.clone()); } catch { }
            }
            return response;
        } catch {
            // Only a copy with the exact requested URL matches this app version.
            try {
                const cached = await cache?.match(event.request);
                if (cached) return cached;
            } catch { }
            return new Response('', { status: 504, statusText: 'offline' });
        }
    }

    // Never cache API calls — always hit the network (nginx → api).
    if (url.pathname.startsWith('/api/')) {
        try {
            return await fetch(event.request);
        } catch {
            return new Response(JSON.stringify({ error: 'offline' }), {
                status: 503,
                headers: { 'Content-Type': 'application/json' }
            });
        }
    }

    const isDocument = event.request.method === 'GET' && (
        event.request.mode === 'navigate'
        || event.request.destination === 'document'
        || !manifestUrlList.includes(event.request.url) && (event.request.headers.get('accept') || '').includes('text/html')
    );

    // Keep the requested SPA route so retry can reopen it when the network returns.
    if (url.origin === baseUrl.origin && isDocument) {
        try {
            return await fetch(event.request);
        } catch {
            return await offlineFallback();
        }
    }

    if (event.request.method === 'GET') {
        const cache = await caches.open(cacheName);
        const cachedResponse = await cache.match(event.request);
        if (cachedResponse) return cachedResponse;
    }

    try {
        const response = await fetch(event.request);
        if (event.request.method === 'GET' && response.ok && url.origin === baseUrl.origin
            && (url.pathname.startsWith('/notion-editor/') || isAvatarRuntimeAsset(url) || isCharacterMediaAsset(url))) {
            // Keep optional media and editor assets after use, so visited
            // galleries and drawings remain available without a full precache.
            try {
                const cache = await caches.open(cacheName);
                await cache.put(event.request, response.clone());
            } catch { }
        }
        return response;
    } catch {
        return new Response('', { status: 504, statusText: 'offline' });
    }
}

async function offlineFallback() {
    try {
        const cache = await caches.open(cacheName);
        const page = await cache.match(new URL(offlinePage, baseUrl).href);
        if (page) return page;
    } catch {
        // Storage can be cleared while the worker is still active.
    }
    return new Response('Du er offline. Tjek din forbindelse, og prøv igen.', {
        status: 503,
        headers: { 'Content-Type': 'text/plain; charset=utf-8' }
    });
}
