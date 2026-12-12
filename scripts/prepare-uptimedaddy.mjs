import { createRequire } from 'node:module';
import { prepareCharacterArt } from './prepare-character-art.mjs';
import { fileURLToPath } from 'node:url';

const sharp = createRequire(new URL('../.tools/character-previews/package.json', import.meta.url))('sharp');
const art = new URL('../assets/characters/uptimedaddy/', import.meta.url);
const web = new URL('../web/wwwroot/images/characters/uptimedaddy/', import.meta.url);
const path = (root, name) => fileURLToPath(new URL(name, root));
const covers = ['monitorering', 'loganalyse', 'tilbage-i-drift'];

for (const [i, id] of covers.entries()) {
    await sharp(path(art, `concepts/0${i + 1}-${id}.png`)).resize(768).webp({quality: 90})
        .toFile(path(web, id + '.webp'));
}

await prepareCharacterArt(art, web);
