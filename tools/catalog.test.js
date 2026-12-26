// node --test tools/catalog.test.js
const test = require('node:test');
const assert = require('node:assert/strict');
const {execFileSync} = require('node:child_process');
const fs = require('node:fs');
const path = require('node:path');
const {createHash} = require('node:crypto');
const makeCatalog = require('./catalog');
const root = path.join(__dirname,'..');
const read = name => fs.readFileSync(path.join(root,name),'utf8');
const data = JSON.parse(read('games.json'));

test('all generated outputs match the source', () => {
  execFileSync(process.execPath,['build.js','--check'],{cwd:root});
  const offline = JSON.parse(read('unity/Assets/MobGames/Resources/MobGames/Offline.json'));
  assert.deepEqual(offline.catalog,data);
  const cards = [...read('index.html').matchAll(/<a class="(hero|tile)" href="https:\/\/play\.google\.com\/store\/apps\/details\?id=([^&"]+)&amp;[^"]+" data-app="[^"]+" data-ios="([^"]*)">([\s\S]*?)<\/a>/g)];
  assert.equal(cards.length,data.apps.length);
  assert.equal(data.featuredId,data.apps[0].id);
  for (const [i,app] of data.apps.entries()) {
    const [,type,id,ios,markup] = cards[i];
    assert.equal(type,i ? 'tile':'hero');
    assert.equal(id,app.id);
    assert.equal(ios,app.iosAppId);
    const escaped = app.name.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
    assert.ok(markup.includes('<b>'+escaped+'</b>'));
    assert.ok(markup.includes('class="rb">AD</em>'));
    assert.equal(new URL(markup.match(/src="([^"]+)"/)[1],'https://more.mo-mb.com/').href,app.iconUrl);
    const icon = fs.readFileSync(path.join(root,'icon',id+'.jpg'));
    assert.equal(icon.toString('base64'),offline.images[id]);
    assert.equal(createHash('sha256').update(icon).digest('hex'),app.iconSha256);
  }
});

test('reject unsafe input before writing any output', () => {
  const valid = { pkg:data.apps[0].id, name:'A', line:'Example', ios:'' };
  for (const rows of [[],[valid,valid],...[{name:''},{pkg:'../icon'},{ios:'a'},{line:'x'.repeat(121)}].map(x=>[{...valid,...x}])])
    assert.throws(()=>makeCatalog(rows,1,root,createHash));
  assert.throws(()=>makeCatalog([valid],0,root,createHash));
});
