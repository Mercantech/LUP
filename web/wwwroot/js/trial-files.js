// The file stays in the browser. The component revokes its object URL on replace/reset/exit.
export async function preview(input, kind) {
    const file = input?.files?.[0];
    if (!file) return null;
    const url = URL.createObjectURL(file);
    try {
        if (kind === "image") {
            if (!/^image\/(png|jpeg|webp)$/.test(file.type)) throw Error();
            const bitmap = await createImageBitmap(file);
            const pixels = bitmap.width * bitmap.height;
            bitmap.close();
            if (pixels > 20000000) throw Error();
        } else {
            if (!/^video\/(mp4|webm)$/.test(file.type)) throw Error();
            const video = document.createElement("video");
            try {
                await new Promise((resolve, reject) => {
                    const timer = setTimeout(reject, 15000);
                    video.onloadedmetadata = () => {
                        clearTimeout(timer);
                        if (!video.videoWidth || !video.videoHeight) reject();
                        else resolve();
                    };
                    video.onerror = () => { clearTimeout(timer); reject(); };
                    video.preload = "metadata";
                    video.src = url;
                });
            } finally {
                video.removeAttribute("src");
                video.load();
            }
        }
        return url;
    } catch {
        URL.revokeObjectURL(url);
        return null;
    }
}

export function release(url) {
    if (url) URL.revokeObjectURL(url);
}

// Trial hand-ins are local downloads, never inline documents with the app's origin.
export function attachments(input) {
    const urls = [];
    try {
        for (const file of input.files) {
            urls.push(URL.createObjectURL(new Blob([file], { type: "application/octet-stream" })));
        }
        return urls;
    } catch (error) {
        urls.forEach(release);
        throw error;
    }
}
