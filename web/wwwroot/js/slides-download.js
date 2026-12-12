export function show(dialog) {
    return new Promise(resolve => {
        dialog.addEventListener('close', () => resolve(), { once: true });
        dialog.showModal();
    });
}

function download(dialog, name, blob) {
    if (!dialog.open || !dialog.isConnected) return;
    const link = document.createElement('a');
    link.download = name;
    link.href = URL.createObjectURL(blob);
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(link.href), 60000);
    dialog.close();
}

export async function save(dialog, stream, name, type) {
    download(dialog, name, new Blob([await stream.arrayBuffer()], { type }));
}

export async function offline(dialog, source, reader, ids, slug) {
    const { buildOffline } = await import('./slides-offline.js');
    download(dialog, slug + '.html', await buildOffline(source, reader, ids));
}
