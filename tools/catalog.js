const fs = require('node:fs');
const path = require('node:path');

function checkIcon(bytes, id) {
  if (bytes.length > 12000 || bytes.readUInt16BE(0) !== 0xffd8 || bytes.readUInt16BE(bytes.length - 2) !== 0xffd9)
    throw new Error('Invalid JPEG or above 12 KB: ' + id);
  for (let i = 2; i + 9 < bytes.length && bytes[i] === 255;) {
    const size = bytes.readUInt16BE(i + 2);
    if (size < 2) break;
    if (bytes[i + 1] === 0xc2 && bytes.readUInt16BE(i + 5) === 128 && bytes.readUInt16BE(i + 7) === 128) return;
    i += 2 + size;
  }
  throw new Error('Expected a 128x128 progressive JPEG: ' + id);
}

module.exports = function makeCatalog(rows, version, root, createHash) {
  if (!Number.isInteger(version) || version < 1 || version > 2147483647 || !rows.length || rows.length > 64)
    throw new Error('Invalid version or app count');
  const ids = new Set(), images = {};
  const apps = rows.map(({pkg:id, name, line:tagline, ios:iosAppId, badge = ''}) => {
    if (typeof id !== 'string' || id.length > 150 || !/^[a-zA-Z][\w]*(\.[a-zA-Z][\w]*)+$/.test(id) || ids.has(id))
      throw new Error('Invalid or duplicate app ID: ' + id);
    ids.add(id);
    if (![name,tagline,badge,iosAppId].every(s => typeof s === 'string' && s === s.trim() && !/[\x00-\x1f]/.test(s)) ||
        !name || name.length > 64 || tagline.length > 120 || badge.length > 12 || !/^\d{0,18}$/.test(iosAppId))
      throw new Error('Invalid fields: ' + id);
    const bytes = fs.readFileSync(path.join(root, 'icon', id + '.jpg'));
    checkIcon(bytes,id);
    images[id] = bytes.toString('base64');
    const iconSha256 = createHash('sha256').update(bytes).digest('hex');
    const iconUrl = 'https://more.mo-mb.com/icon/' + id + '.jpg?v=' + iconSha256.slice(0,12);
    return {id, iosAppId, name, tagline, badge, iconUrl, iconSha256, enabled:true, weight:1};
  });
  const catalog = {schemaVersion:1, version, featuredId:apps[0].id, apps};
  if (Buffer.byteLength(JSON.stringify(catalog,null,2) + '\n') > 65536) throw new Error('Catalog exceeds 64 KiB');
  return {catalog, images};
};
