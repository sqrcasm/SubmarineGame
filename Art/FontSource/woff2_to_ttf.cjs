// WOFF2 -> TrueType (sfnt) decoder, for the manual's book serif (EB Garamond, SIL OFL 1.1).
// Unity's font importer reads .ttf/.otf only, and the EB Garamond on this machine came as WOFF2, so this unpacks it
// with Node's built-in Brotli and rebuilds the transformed glyf/loca/hmtx tables per the W3C WOFF2 spec (section 5).
// Usage: node woff2_to_ttf.cjs <in.woff2> <out.ttf>
'use strict';
const fs = require('fs');
const zlib = require('zlib');

const KNOWN_TAGS = ['cmap', 'head', 'hhea', 'hmtx', 'maxp', 'name', 'OS/2', 'post', 'cvt ', 'fpgm', 'glyf', 'loca',
  'prep', 'CFF ', 'VORG', 'EBDT', 'EBLC', 'gasp', 'hdmx', 'kern', 'LTSH', 'PCLT', 'VDMX', 'vhea', 'vmtx', 'BASE', 'GDEF',
  'GPOS', 'GSUB', 'EBSC', 'JSTF', 'MATH', 'CBDT', 'CBLC', 'COLR', 'CPAL', 'SVG ', 'sbix', 'acnt', 'avar', 'bdat', 'bloc',
  'bsln', 'cvar', 'fdsc', 'feat', 'fmtx', 'fvar', 'gvar', 'hsty', 'just', 'lcar', 'mort', 'morx', 'opbd', 'prop', 'trak',
  'Zapf', 'Silf', 'Glat', 'Gloc', 'Feat', 'Sill'];

class Reader {
  constructor(buf, pos = 0, end = buf.length) { this.b = buf; this.p = pos; this.end = end; }
  need(n) { if (this.p + n > this.end) throw new Error('read past end'); }
  u8() { this.need(1); return this.b[this.p++]; }
  u16() { this.need(2); const v = this.b.readUInt16BE(this.p); this.p += 2; return v; }
  i16() { this.need(2); const v = this.b.readInt16BE(this.p); this.p += 2; return v; }
  u32() { this.need(4); const v = this.b.readUInt32BE(this.p); this.p += 4; return v; }
  bytes(n) { this.need(n); const v = this.b.subarray(this.p, this.p + n); this.p += n; return v; }
  base128() {
    let v = 0;
    for (let i = 0; i < 5; i++) {
      const c = this.u8();
      if (i === 0 && c === 0x80) throw new Error('bad UIntBase128');
      if (v & 0xfe000000) throw new Error('UIntBase128 overflow');
      v = (v << 7) | (c & 0x7f);
      if (!(c & 0x80)) return v >>> 0;
    }
    throw new Error('UIntBase128 too long');
  }
  u255() {
    const code = this.u8();
    if (code === 253) return this.u16();
    if (code === 255) return this.u8() + 253;
    if (code === 254) return this.u8() + 506;
    return code;
  }
}

function withSign(flag, v) { return (flag & 1) ? v : -v; }

// Decodes one simple glyph's points from the flag and glyph streams (spec 5.2, the triplet encoding).
function decodePoints(flags, glyphs, n) {
  const pts = new Array(n);
  let x = 0, y = 0;
  for (let i = 0; i < n; i++) {
    let flag = flags.u8();
    const onCurve = !(flag >> 7);
    flag &= 0x7f;
    let dx, dy;
    if (flag < 10) {
      dx = 0;
      dy = withSign(flag, ((flag & 14) << 7) + glyphs.u8());
    } else if (flag < 20) {
      dx = withSign(flag, (((flag - 10) & 14) << 7) + glyphs.u8());
      dy = 0;
    } else if (flag < 84) {
      const b0 = flag - 20, b1 = glyphs.u8();
      dx = withSign(flag, 1 + (b0 & 0x30) + (b1 >> 4));
      dy = withSign(flag >> 1, 1 + ((b0 & 0x0c) << 2) + (b1 & 0x0f));
    } else if (flag < 120) {
      const b0 = flag - 84, b1 = glyphs.u8(), b2 = glyphs.u8();
      dx = withSign(flag, 1 + (Math.floor(b0 / 12) << 8) + b1);
      dy = withSign(flag >> 1, 1 + (((b0 % 12) >> 2) << 8) + b2);
    } else if (flag < 124) {
      const b1 = glyphs.u8(), b2 = glyphs.u8(), b3 = glyphs.u8();
      dx = withSign(flag, (b1 << 4) + (b2 >> 4));
      dy = withSign(flag >> 1, ((b2 & 0x0f) << 8) + b3);
    } else {
      const b1 = glyphs.u8(), b2 = glyphs.u8(), b3 = glyphs.u8(), b4 = glyphs.u8();
      dx = withSign(flag, (b1 << 8) + b2);
      dy = withSign(flag >> 1, (b3 << 8) + b4);
    }
    x += dx; y += dy;
    pts[i] = { x, y, on: onCurve };
  }
  return pts;
}

// Encodes a simple glyph in the plain glyf format (no flag repeats; short or word deltas).
function encodeSimple(endPts, pts, instr, bbox, overlap) {
  const flagsOut = [], xs = [], ys = [];
  let px = 0, py = 0;
  pts.forEach((p, i) => {
    let f = p.on ? 0x01 : 0;
    if (i === 0 && overlap) f |= 0x40;
    const dx = p.x - px, dy = p.y - py;
    if (dx === 0) f |= 0x10;
    else if (dx >= -255 && dx <= 255) { f |= 0x02; if (dx > 0) f |= 0x10; xs.push({ b: 1, v: Math.abs(dx) }); }
    else xs.push({ b: 2, v: dx });
    if (dy === 0) f |= 0x20;
    else if (dy >= -255 && dy <= 255) { f |= 0x04; if (dy > 0) f |= 0x20; ys.push({ b: 1, v: Math.abs(dy) }); }
    else ys.push({ b: 2, v: dy });
    flagsOut.push(f);
    px = p.x; py = p.y;
  });
  const size = 10 + endPts.length * 2 + 2 + instr.length + flagsOut.length
    + [...xs, ...ys].reduce((a, c) => a + c.b, 0);
  const out = Buffer.alloc(size);
  let o = 0;
  out.writeInt16BE(endPts.length, o); o += 2;
  for (const v of bbox) { out.writeInt16BE(v, o); o += 2; }
  for (const e of endPts) { out.writeUInt16BE(e, o); o += 2; }
  out.writeUInt16BE(instr.length, o); o += 2;
  instr.copy(out, o); o += instr.length;
  for (const f of flagsOut) out[o++] = f;
  for (const c of [...xs, ...ys]) {
    if (c.b === 1) out[o++] = c.v; else { out.writeInt16BE(c.v, o); o += 2; }
  }
  return out;
}

function reconstructGlyf(data) {
  const r = new Reader(data);
  r.u16(); // reserved
  const optionFlags = r.u16();
  const numGlyphs = r.u16();
  const indexFormat = r.u16();
  const sizes = [];
  for (let i = 0; i < 7; i++) sizes.push(r.u32());
  let off = r.p;
  const streams = sizes.map(s => { const st = new Reader(data, off, off + s); off += s; return st; });
  const [nContour, nPoints, flagS, glyphS, compS, bboxS, instrS] = streams;
  let overlap = null;
  if (optionFlags & 1) overlap = data.subarray(off, off + ((numGlyphs + 7) >> 3));
  const bitmapLen = ((numGlyphs + 31) >> 5) << 2;
  const bboxBitmap = bboxS.bytes(bitmapLen);
  const hasBbox = i => (bboxBitmap[i >> 3] & (0x80 >> (i & 7))) !== 0;
  const glyphsOut = [];
  const xMins = new Array(numGlyphs).fill(0);
  for (let g = 0; g < numGlyphs; g++) {
    const nc = nContour.i16();
    if (nc === 0) {
      if (hasBbox(g)) throw new Error('empty glyph with a bbox: ' + g);
      glyphsOut.push(Buffer.alloc(0));
      continue;
    }
    if (nc === -1) {
      if (!hasBbox(g)) throw new Error('composite glyph without bbox: ' + g);
      const bbox = [bboxS.i16(), bboxS.i16(), bboxS.i16(), bboxS.i16()];
      xMins[g] = bbox[0];
      const start = compS.p;
      let flags, haveInstr = false;
      do {
        flags = compS.u16(); compS.u16();
        compS.p += (flags & 0x0001) ? 4 : 2;
        if (flags & 0x0008) compS.p += 2;
        else if (flags & 0x0040) compS.p += 4;
        else if (flags & 0x0080) compS.p += 8;
        if (flags & 0x0100) haveInstr = true;
      } while (flags & 0x0020);
      const comp = data.subarray(start, compS.p);
      let instr = Buffer.alloc(0);
      if (haveInstr) instr = instrS.bytes(glyphS.u255());
      const out = Buffer.alloc(10 + comp.length + (haveInstr ? 2 + instr.length : 0));
      out.writeInt16BE(-1, 0);
      bbox.forEach((v, i) => out.writeInt16BE(v, 2 + i * 2));
      comp.copy(out, 10);
      if (haveInstr) { out.writeUInt16BE(instr.length, 10 + comp.length); instr.copy(out, 12 + comp.length); }
      glyphsOut.push(out);
      continue;
    }
    if (nc < 0) throw new Error('bad contour count ' + nc);
    const endPts = [];
    let total = 0;
    for (let c = 0; c < nc; c++) { total += nPoints.u255(); endPts.push(total - 1); }
    const pts = decodePoints(flagS, glyphS, total);
    const instr = instrS.bytes(glyphS.u255());
    let bbox;
    if (hasBbox(g)) bbox = [bboxS.i16(), bboxS.i16(), bboxS.i16(), bboxS.i16()];
    else {
      bbox = [Infinity, Infinity, -Infinity, -Infinity];
      for (const p of pts) {
        bbox[0] = Math.min(bbox[0], p.x); bbox[1] = Math.min(bbox[1], p.y);
        bbox[2] = Math.max(bbox[2], p.x); bbox[3] = Math.max(bbox[3], p.y);
      }
    }
    xMins[g] = bbox[0];
    const ov = overlap && (overlap[g >> 3] & (0x80 >> (g & 7))) !== 0;
    glyphsOut.push(encodeSimple(endPts, pts, instr, bbox, ov));
  }
  // Glyphs 4-byte aligned, as the reference decoder writes them.
  const offsets = [];
  let total = 0;
  for (const gl of glyphsOut) { offsets.push(total); total += (gl.length + 3) & ~3; }
  offsets.push(total);
  const glyf = Buffer.alloc(total);
  glyphsOut.forEach((gl, i) => gl.copy(glyf, offsets[i]));
  let loca;
  if (indexFormat === 0) {
    loca = Buffer.alloc(offsets.length * 2);
    offsets.forEach((o, i) => loca.writeUInt16BE(o >> 1, i * 2));
  } else {
    loca = Buffer.alloc(offsets.length * 4);
    offsets.forEach((o, i) => loca.writeUInt32BE(o, i * 4));
  }
  return { glyf, loca, numGlyphs, xMins };
}

function reconstructHmtx(data, numGlyphs, numHMetrics, xMins) {
  const r = new Reader(data);
  const flags = r.u8();
  const adv = [];
  for (let i = 0; i < numHMetrics; i++) adv.push(r.u16());
  const lsb = [];
  for (let i = 0; i < numHMetrics; i++) lsb.push((flags & 1) ? xMins[i] : r.i16());
  for (let i = numHMetrics; i < numGlyphs; i++) lsb.push((flags & 2) ? xMins[i] : r.i16());
  const out = Buffer.alloc(numHMetrics * 4 + (numGlyphs - numHMetrics) * 2);
  let o = 0;
  for (let i = 0; i < numGlyphs; i++) {
    if (i < numHMetrics) { out.writeUInt16BE(adv[i], o); o += 2; }
    out.writeInt16BE(lsb[i], o); o += 2;
  }
  return out;
}

function checksum(buf) {
  let sum = 0;
  const padded = buf.length % 4 ? Buffer.concat([buf, Buffer.alloc(4 - buf.length % 4)]) : buf;
  for (let i = 0; i < padded.length; i += 4) sum = (sum + padded.readUInt32BE(i)) >>> 0;
  return sum;
}

function decode(woff) {
  const r = new Reader(woff);
  if (r.u32() !== 0x774f4632) throw new Error('not WOFF2');
  const flavor = r.u32();
  if (flavor === 0x74746366) throw new Error('font collections are not supported');
  r.u32(); // length
  const numTables = r.u16();
  r.u16(); r.u32(); // reserved, totalSfntSize
  const compressedSize = r.u32();
  r.p += 2 + 2 + 4 * 5; // versions, metadata and private blocks (ignored)
  const tables = [];
  for (let i = 0; i < numTables; i++) {
    const flags = r.u8();
    const idx = flags & 0x3f;
    const tag = idx === 63 ? r.bytes(4).toString('latin1') : KNOWN_TAGS[idx];
    const version = flags >> 6;
    const origLength = r.base128();
    const nullTransform = (tag === 'glyf' || tag === 'loca') ? version === 3 : version === 0;
    const transformLength = nullTransform ? origLength : r.base128();
    tables.push({ tag, version, origLength, transformLength, transformed: !nullTransform });
  }
  const stream = zlib.brotliDecompressSync(woff.subarray(r.p, r.p + compressedSize));
  let off = 0;
  for (const t of tables) { t.data = stream.subarray(off, off + t.transformLength); off += t.transformLength; }
  const byTag = Object.fromEntries(tables.map(t => [t.tag, t]));
  const out = {};
  for (const t of tables) if (!t.transformed) out[t.tag] = Buffer.from(t.data);
  let xMins = null, numGlyphs = null;
  if (byTag.glyf && byTag.glyf.transformed) {
    const g = reconstructGlyf(byTag.glyf.data);
    out.glyf = g.glyf; out.loca = g.loca; xMins = g.xMins; numGlyphs = g.numGlyphs;
    // The head table's indexToLocFormat must agree with the loca we wrote.
    const fmt = g.loca.length === (g.numGlyphs + 1) * 2 ? 0 : 1;
    out.head.writeInt16BE(fmt, 50);
  }
  if (byTag.hmtx && byTag.hmtx.transformed) {
    if (!xMins) throw new Error('transformed hmtx needs the glyf table');
    out.hmtx = reconstructHmtx(byTag.hmtx.data, numGlyphs, out.hhea.readUInt16BE(34), xMins);
  }
  // Rebuild the sfnt: table records sorted by tag, each table 4-byte aligned.
  const tags = Object.keys(out).sort();
  const n = tags.length;
  let pow = 1, sel = 0;
  while (pow * 2 <= n) { pow *= 2; sel++; }
  const header = Buffer.alloc(12 + n * 16);
  header.writeUInt32BE(flavor, 0);
  header.writeUInt16BE(n, 4);
  header.writeUInt16BE(pow * 16, 6);
  header.writeUInt16BE(sel, 8);
  header.writeUInt16BE(n * 16 - pow * 16, 10);
  out.head.writeUInt32BE(0, 8); // checkSumAdjustment, set below
  let offset = header.length;
  const parts = [header];
  tags.forEach((tag, i) => {
    const data = out[tag];
    const rec = 12 + i * 16;
    header.write(tag, rec, 4, 'latin1');
    header.writeUInt32BE(checksum(data), rec + 4);
    header.writeUInt32BE(offset, rec + 8);
    header.writeUInt32BE(data.length, rec + 12);
    const padded = (data.length + 3) & ~3;
    parts.push(data, Buffer.alloc(padded - data.length));
    offset += padded;
  });
  const font = Buffer.concat(parts);
  const headOffset = header.readUInt32BE(12 + tags.indexOf('head') * 16 + 8);
  font.writeUInt32BE((0xb1b0afba - checksum(font)) >>> 0, headOffset + 8);
  return font;
}

if (require.main === module) {
  const [, , src, dst] = process.argv;
  if (!src || !dst) { console.error('usage: node woff2_to_ttf.cjs <in.woff2> <out.ttf>'); process.exit(2); }
  const ttf = decode(fs.readFileSync(src));
  fs.writeFileSync(dst, ttf);
  console.log(`${src} -> ${dst} (${ttf.length} bytes)`);
}

module.exports = { decode };
