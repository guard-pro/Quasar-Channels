const fs = require('node:fs');
const path = require('node:path');
const sharp = require('sharp');
(async () => {
  const root = path.resolve(__dirname, '..');
  const assets = path.join(root, 'Assets');
  const pkg = path.join(root, 'node_modules', 'flag-icons');
  const codes = fs.readFileSync(path.join(assets,'countries.tsv'),'utf8').split(/\r?\n/).filter(x=>x.trim()).map(x=>x.split('\t')[0]);
  const layers = [];
  const missing = [];
  for (let i=0;i<codes.length;i++) {
    const f = path.join(pkg,'flags','4x3',codes[i].toLowerCase()+'.svg');
    if (!fs.existsSync(f)) { missing.push(codes[i]); continue; }
    const input = await sharp(f).resize(32,24,{fit:'fill'}).png().toBuffer();
    layers.push({input,left:(i%16)*32,top:Math.floor(i/16)*24});
  }
  if (!layers.length) throw Error('No flag assets located');
  await sharp({create:{width:512,height:Math.ceil(codes.length/16)*24,channels:4,background:'#00000000'}}).composite(layers).png().toFile(path.join(assets,'flags.png'));
  fs.copyFileSync(path.join(pkg,'LICENSE'),path.join(assets,'FLAG-LICENSE.txt'));
  console.log(`Prepared ${layers.length} flat SVG flags. Unavailable codes: ${missing.join(', ') || 'none'}`);
})().catch(e=>{console.error(e);process.exit(1)});
