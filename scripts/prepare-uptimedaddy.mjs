import { createRequire } from 'node:module';
import { mkdir, readFile } from 'node:fs/promises';
import { execFileSync } from 'node:child_process';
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

const settings = JSON.parse(await readFile(new URL('artwork.json', art), 'utf8'));
await mkdir(new URL('animations/', web), { recursive: true });

for (const id of Object.keys(settings.motifs)) {
    if (!id.startsWith('animations/')) {
        const original = sharp(path(web, id + '.png'));
        const meta = await original.metadata();
        if (id === 'portrait' ? !meta.hasAlpha : meta.width !== 1536 || meta.height !== 1024)
            throw Error('Uventet originalformat i ' + id);
        await original.resize(768).webp({quality: id === 'portrait' ? 90 : 85}).toFile(path(web, id + '.webp'));
        continue;
    }

    // Six hand-posed cells, with longer holds for the initial situation and the outcome.
    const sheet = path(art, id + '/sheet.png');
    const { width, height } = await sharp(sheet).metadata();
    if (width !== 1536 || height !== 1024) throw Error('Forventer et ark med 3 × 2 ruder i ' + id);
    const frames = await Promise.all(Array.from({length: 6}, (_, i) =>
        sharp(sheet).extract({left: i % 3 * 512, top: Math.floor(i / 3) * 512, width: 512, height: 512})
            .removeAlpha().raw().toBuffer()));
    const order = [0,0,0,1,1,2,2,3,3,4,4,4,5,5,5];
    const filter = '[0:v]split[frames][colors];[colors]palettegen=reserve_transparent=0[p];[frames][p]paletteuse=dither=bayer:bayer_scale=3';
    execFileSync('ffmpeg', ['-loglevel','error','-y','-f','rawvideo','-pix_fmt','rgb24','-s','512x512',
        '-framerate','4','-i','pipe:0','-filter_complex',filter,'-loop','0',path(web, id + '.gif')],
        {input: Buffer.concat(order.map(i => frames[i])), windowsHide: true});
    await sharp(sheet).extract({left:0,top:0,width:512,height:512}).png().toFile(path(web, id + '.png'));
    const output = await sharp(path(web, id + '.gif'), {animated:true}).metadata();
    if (output.pages !== order.length || output.pageHeight !== 512 || output.width !== 512 ||
        output.delay.reduce((a, b) => a + b, 0) !== 3750) throw Error('Kontrollér animationen ' + id);
}
