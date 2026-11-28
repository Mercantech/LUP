if (Math.random() < 0.5) {
    document.getElementById('offline-character').src = '/images/characters/gummianden/reactions/pair-debugging.webp';
    document.getElementById('offline-message').textContent =
        'Hej, det er Gummianden! Lad os fejlfinde. Kan du åbne en anden hjemmeside? Hvis den heller ikke virker, så tjek Wi-Fi eller mobildata.';
}

document.querySelector('.retry').addEventListener('click', event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    if (location.pathname === '/offline/index.html') return;

    event.preventDefault();
    location.reload();
});
