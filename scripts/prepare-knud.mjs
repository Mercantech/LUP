import { prepareCharacterArt } from './prepare-character-art.mjs';

await prepareCharacterArt(
    new URL('../assets/characters/knud/', import.meta.url),
    new URL('../web/wwwroot/images/characters/knud/', import.meta.url)
);
