/** Browser clipboards can expose the same file through both lists. */
export function transferredImages(data: DataTransfer): File[] {
  const files = Array.from(data.files);
  if (!files.length) {
    for (const item of data.items) {
      const file = item.kind === 'file' && item.getAsFile();
      if (file) files.push(file);
    }
  }
  return files.filter(file => file.type.startsWith('image/') ||
    (!file.type && /\.(png|jpe?g|gif|webp)$/i.test(file.name)));
}
