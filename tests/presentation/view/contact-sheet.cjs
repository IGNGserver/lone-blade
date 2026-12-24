// Optional visual review after verify.py --captures. This exercises the sprite
// atlas and the actual painter commands, not Unity importers or a WebGL build.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const root = path.resolve(__dirname, '../../..');
const output = path.join(process.env.BUILD_SCRATCH_ROOT ||
  path.join(process.env.HOME, '.build/lone-blade/gf-round2-m7m8/view'), 'frames');
const scratch = fs.realpathSync(output);
if (scratch === root || scratch.startsWith(root + path.sep)) throw Error('Use external scratch');
const resources = path.join(root, 'Unity/Assets/Resources');
const atlas = {};
const sheets = {};
for (const row of fs.readFileSync(path.join(resources, 'frames.txt'), 'utf8').trim().split(/\r?\n/)) {
  const [sheet, key, ...rect] = row.split(' ');
  atlas[key] = [sheet, ...rect.map(Number)];
  if (!sheets[sheet]) {
    sheets[sheet] = 'data:image/png;base64,' + fs.readFileSync(path.join(resources, sheet + '.png')).toString('base64');
  }
}
const files = fs.readdirSync(scratch).filter(name => name.endsWith('.json')).sort();
if (files.length === 0) throw Error('Run verify.py --captures first');

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await page.evaluate(async ({ sheets, atlas, count }) => {
      const tiles = {};
      await Promise.all(Object.entries(sheets).map(async ([name, data]) => {
        const image = new Image();
        image.src = data;
        await image.decode();
        tiles[name] = image;
      }));
      const grid = document.createElement('canvas');
      grid.width = 3 * 480;
      grid.height = Math.ceil(count / 3) * 270;
      const frame = document.createElement('canvas');
      frame.width = 640;
      frame.height = 360;
      const ctx = frame.getContext('2d');
      ctx.imageSmoothingEnabled = false;
      window.render = ({ layers, index }) => {
        ctx.clearRect(0, 0, 640, 360);
        for (const { Key, X, Y, W, H, Angle, Flip, Color } of layers) {
          ctx.save();
          ctx.translate(X, Y);
          ctx.rotate(Angle * Math.PI / 180);
          if (Flip) ctx.scale(-1, 1);
          ctx.globalAlpha = (Color & 255) / 255;
          ctx.fillStyle = '#' + (Color >>> 8).toString(16).padStart(6, '0');
          if (Key === '-') ctx.fillRect(-W / 2, -H / 2, W, H);
          else {
            const [sheet, ...rect] = atlas[Key];
            ctx.drawImage(tiles[sheet], ...rect, -W / 2, -H / 2, W, H);
          }
          ctx.restore();
        }
        grid.getContext('2d').drawImage(frame, index % 3 * 480, Math.floor(index / 3) * 270, 480, 270);
        return frame.toDataURL();
      };
      window.sheet = () => grid.toDataURL();
    }, { sheets, atlas, count: files.length });
    function save(file, data) {
      fs.writeFileSync(path.join(scratch, file), Buffer.from(data.split(',')[1], 'base64'));
    }
    for (const [index, file] of files.entries()) {
      const layers = JSON.parse(fs.readFileSync(path.join(scratch, file), 'utf8'));
      save(file.replace('.json', '.png'), await page.evaluate(arg => window.render(arg), { layers, index }));
    }
    save('sheet.png', await page.evaluate(() => window.sheet()));
    console.log('PASS Chromium atlas preview, ' + files.length + ' frames, order ' + files.join(', '));
  } finally {
    await browser.close();
  }
})().catch(err => { console.error(err); process.exitCode = 1; });
