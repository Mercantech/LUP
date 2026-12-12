// Extract 512 px stickers from transparent ImageGen sheets. Pass the directory of
// the eight native ImageGen sheets only when rebuilding the PNGs from scratch.
import { createHash } from 'node:crypto';
import fs from 'node:fs/promises';
import { createRequire } from 'node:module';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { openCharacterOriginal } from './character-originals.mjs';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const sharp = createRequire(path.join(root, '.tools/character-previews/package.json'))('sharp');

function guidFor(image) {
    // UUIDv5 in the same URL namespace as the existing LUP character reactions.
    const namespace = Buffer.from('6ba7b8119dad11d180b400c04fd430c8', 'hex');
    const hash = createHash('sha1').update(namespace).update('https://lup.dk' + image).digest();
    hash[6] = (hash[6] & 15) | 80;
    hash[8] = (hash[8] & 63) | 128;
    const hex = hash.toString('hex');
    return [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20, 32)].join('-');
}

export async function registerCharacterEmojiSheets(character, displayName, sheetsDir) {
    const { sheets } = JSON.parse(await fs.readFile(path.join(root, 'assets/characters', character, 'reactions.json'), 'utf8'));
    const catalogPath = path.join(root, 'assets/characters/reactions-catalog.json');
    const catalog = JSON.parse(await fs.readFile(catalogPath, 'utf8'));
    const entries = [];
    const hashes = new Set();
    const size = 512;

    for (const sheet of sheets) {
        if (sheet.reactions.length !== 6) throw new Error('Expected six stickers per sheet.');
        const source = sheetsDir ? await fs.readFile(path.join(sheetsDir, sheet.sourceArtifact)) : null;
        if (source && createHash('sha256').update(source).digest('hex') !== sheet.sha256)
            throw new Error('Wrong source for ' + sheet.sourceArtifact);
        for (const [index, item] of sheet.reactions.entries()) {
            const { id, title, alt, offsetX = 0, cropWidth = size } = item;
            if (!/^[a-z0-9-]+$/.test(id) || entries.some(entry => entry.id === id) || !title || !alt.startsWith(displayName + ' '))
                throw new Error('Invalid reaction: ' + id);
            const image = `/images/characters/${character}/reactions/${id}.png`;
            // Some props cross the nominal cell boundary. Move the crop into
            // the gutter and only scale down if the artwork exceeds one cell.
            const left = index % 3 * size + offsetX;
            const top = Math.floor(index / 3) * size;
            const bytes = source
                ? await sharp(source).extract({ left, top, width: cropWidth, height: size })
                    .resize(size, size, { fit: 'contain', withoutEnlargement: true, background: '#00000000' })
                    .png({ compressionLevel: 9 }).toBuffer()
                : (await openCharacterOriginal(image)).bytes;
            const { width, height, hasAlpha } = await sharp(bytes).metadata();
            if (width !== size || height !== size || !hasAlpha) throw new Error('Invalid dimensions or alpha: ' + id);
            const alpha = await sharp(bytes).extractChannel('alpha').raw().toBuffer();
            const edge = alpha.some((a, i) => a > 16 && (i < size || i >= size * (size - 1) || i % size === 0 || i % size === size - 1));
            if (edge || !alpha.includes(0) || !alpha.some(a => a > 240)) throw new Error('Check silhouette: ' + id);
            hashes.add(createHash('sha256').update(bytes).digest('hex'));
            if (source) {
                const output = path.join(root, 'web/wwwroot', image);
                await fs.mkdir(path.dirname(output), { recursive: true });
                await fs.writeFile(output, bytes);
            }
            entries.push({ id, character, title, image, alt, width, height, guid: guidFor(image), name: character + '_' + id.replaceAll('-', '_') });
        }
    }
    if (entries.length !== 48 || hashes.size !== 48) throw new Error('Expected 48 unique emoji PNGs.');
    const first = catalog.entries.findIndex(item => item.character === character);
    catalog.entries = catalog.entries.filter(item => item.character !== character);
    catalog.entries.splice(first < 0 ? catalog.entries.length : first, 0, ...entries);
    await fs.writeFile(catalogPath, JSON.stringify(catalog, null, 2) + '\n');
    console.log(JSON.stringify({ registered: entries.length, catalogTotal: catalog.entries.length }));
}
