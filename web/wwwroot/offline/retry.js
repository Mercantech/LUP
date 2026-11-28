document.querySelector('.retry').addEventListener('click', event => {
    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    if (location.pathname === '/offline/index.html') return;

    event.preventDefault();
    location.reload();
});
