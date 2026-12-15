export function newTab() {
    const tab = window.open("about:blank", "_blank");
    if (tab) tab.opener = null;
    return {
        show(value) {
            const url = new URL(value);
            if (!tab || tab.closed || url.protocol !== "https:" || url.pathname !== "/open") return false;
            tab.location.replace(url.href);
            return true;
        },
        cancel() { if (tab && !tab.closed) tab.close(); }
    };
}

export async function downloadSource(name, source) {
    const link = document.createElement("a");
    const file = new Blob([await source.arrayBuffer()], {type: "application/zip"});
    link.href = URL.createObjectURL(file);
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 5000);
}
