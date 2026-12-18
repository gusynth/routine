import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { deflateSync } from "node:zlib";

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), "..");

/*
 * Monograma R gótico livre 16x16 (10x12 + contorno 1px preto 8-direções, fundo transparente) —
 * irmão direto do monograma K do Krono (mesma geometria de esporas, serifa gótica e degradê osso->cinza).
 */
const R_ROWS = [
  "11111111..",
  ".111..111.",
  ".111...111",
  ".111...111",
  ".111..111.",
  "11111111..",
  ".111111...",
  ".111.111..",
  ".111..111.",
  ".111...111",
  ".111...111",
  "11111..111",
];

const SHADE_KEYS = [
  "S0", "S1", "S2", "S3", "S4", "S5",
  "S6", "S7", "S8", "S9", "S10", "S11",
];

const TRAY_R_16 = Array.from({ length: 16 }, (_, y) =>
  Array.from({ length: 16 }, (_, x) => {
    const ry = y - 2;
    const rx = x - 3;
    if (ry >= 0 && ry < 12 && rx >= 0 && rx < 10 && R_ROWS[ry][rx] === "1") {
      return "W";
    }
    return ".";
  })
);

const APP_ICON_16 = Array.from({ length: 16 }, (_, y) =>
  Array.from({ length: 16 }, (_, x) => {
    const ry = y - 2;
    const rx = x - 3;
    if (ry >= 0 && ry < 12 && rx >= 0 && rx < 10 && R_ROWS[ry][rx] === "1") {
      return SHADE_KEYS[ry];
    }
    return ".";
  })
);

const PLAQUE_ICON_20 = Array.from({ length: 20 }, (_, y) =>
  Array.from({ length: 20 }, (_, x) => {
    // Crisp white 1px pixel frame matching Krono's desktop icon
    if (y === 0 || y === 19 || x === 0 || x === 19) return "F";
    // Subtle 4 inner corner rivets
    if ((x === 2 || x === 17) && (y === 2 || y === 17)) return "C";
    const ry = y - 4;
    const rx = x - 5;
    if (ry >= 0 && ry < 12 && rx >= 0 && rx < 10 && R_ROWS[ry][rx] === "1") {
      return SHADE_KEYS[ry];
    }
    return "K";
  })
);

const PALETTE = {
  ".": [0, 0, 0, 0],
  K: [0, 0, 0, 255],
  V: [5, 5, 5, 255],
  E: [34, 34, 34, 255],
  C: [64, 64, 64, 255],
  F: [232, 232, 232, 255],
  W: [245, 245, 245, 255],
  G: [52, 211, 116, 255],
  S0: [245, 245, 245, 255],
  S1: [236, 236, 236, 255],
  S2: [224, 224, 224, 255],
  S3: [208, 208, 208, 255],
  S4: [190, 190, 190, 255],
  S5: [172, 172, 172, 255],
  S6: [154, 154, 154, 255],
  S7: [148, 148, 148, 255],
  S8: [136, 136, 136, 255],
  S9: [124, 124, 124, 255],
  S10: [112, 112, 112, 255],
  S11: [100, 100, 100, 255],
};

const CRC_TABLE = (() => {
  const table = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) {
      c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
    }
    table[n] = c >>> 0;
  }
  return table;
})();

function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) {
    c = CRC_TABLE[(c ^ buf[i]) & 0xff] ^ (c >>> 8);
  }
  return (c ^ 0xffffffff) >>> 0;
}

function pngChunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const typeBuf = Buffer.from(type, "ascii");
  const crcBuf = Buffer.alloc(4);
  crcBuf.writeUInt32BE(crc32(Buffer.concat([typeBuf, data])), 0);
  return Buffer.concat([len, typeBuf, data, crcBuf]);
}

function encodePng(width, height, rgba) {
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8;
  ihdr[9] = 6;
  ihdr[10] = 0;
  ihdr[11] = 0;
  ihdr[12] = 0;

  const raw = Buffer.alloc(height * (1 + width * 4));
  for (let y = 0; y < height; y++) {
    const rowStart = y * (1 + width * 4);
    raw[rowStart] = 0;
    rgba.copy(raw, rowStart + 1, y * width * 4, (y + 1) * width * 4);
  }

  return Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    pngChunk("IHDR", ihdr),
    pngChunk("IDAT", deflateSync(raw, { level: 9 })),
    pngChunk("IEND", Buffer.alloc(0)),
  ]);
}

function rasterizeGridPng(grid, size, { outline = false } = {}) {
  const rgba = Buffer.alloc(size * size * 4);
  const gSize = grid.length;
  for (let y = 0; y < size; y++) {
    const gy = Math.floor((y * gSize) / size);
    const row = grid[gy];
    for (let x = 0; x < size; x++) {
      const gx = Math.floor((x * gSize) / size);
      let ch = row[gx];
      if (outline && ch === ".") {
        let nearFill = false;
        for (let dy = -1; dy <= 1 && !nearFill; dy++) {
          for (let dx = -1; dx <= 1 && !nearFill; dx++) {
            if (dx === 0 && dy === 0) continue;
            const n = grid[gy + dy]?.[gx + dx];
            if (n && n !== ".") nearFill = true;
          }
        }
        if (nearFill) ch = "K";
      }
      const [r, g, b, a] = PALETTE[ch] ?? PALETTE["."];
      const offset = (y * size + x) * 4;
      rgba[offset] = r;
      rgba[offset + 1] = g;
      rgba[offset + 2] = b;
      rgba[offset + 3] = a;
    }
  }
  return encodePng(size, size, rgba);
}

function encodeIco(pngBuffers) {
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(pngBuffers.length, 4);

  let offset = 6 + pngBuffers.length * 16;
  const entries = pngBuffers.map(({ size, buf }) => {
    const entry = Buffer.alloc(16);
    entry[0] = size >= 256 ? 0 : size;
    entry[1] = size >= 256 ? 0 : size;
    entry[2] = 0;
    entry[3] = 0;
    entry.writeUInt16LE(1, 4);
    entry.writeUInt16LE(32, 6);
    entry.writeUInt32LE(buf.length, 8);
    entry.writeUInt32LE(offset, 12);
    offset += buf.length;
    return entry;
  });

  return Buffer.concat([header, ...entries, ...pngBuffers.map((p) => p.buf)]);
}

function buildPixelSvg() {
  const rects = [
    '<rect x="0" y="0" width="20" height="20" fill="#E8E8E8"/>',
    '<rect x="1" y="1" width="18" height="18" fill="#000000"/>',
    '<rect x="2" y="2" width="1" height="1" fill="#404040"/>',
    '<rect x="17" y="2" width="1" height="1" fill="#404040"/>',
    '<rect x="2" y="17" width="1" height="1" fill="#404040"/>',
    '<rect x="17" y="17" width="1" height="1" fill="#404040"/>',
  ];
  for (let y = 0; y < 12; y++) {
    const [r, g, b] = PALETTE[SHADE_KEYS[y]];
    const hex = `#${r.toString(16).padStart(2, "0")}${g.toString(16).padStart(2, "0")}${b.toString(16).padStart(2, "0")}`;
    for (let x = 0; x < 10; x++) {
      if (R_ROWS[y][x] === "1") {
        rects.push(`<rect x="${x + 5}" y="${y + 4}" width="1" height="1" fill="${hex}"/>`);
      }
    }
  }
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 20" shape-rendering="crispEdges">${rects.join("")}</svg>\n`;
}

function writeOut(relPath, buf) {
  const full = resolve(ROOT, relPath);
  mkdirSync(dirname(full), { recursive: true });
  writeFileSync(full, buf);
}

const icoSizes = [16, 32, 48, 64, 128, 256];
const appIcoPngs = icoSizes.map((size) => ({
  size,
  buf: rasterizeGridPng(PLAQUE_ICON_20, size),
}));
const trayIcoPngs = [16, 32].map((size) => ({
  size,
  buf: rasterizeGridPng(TRAY_R_16, size, { outline: true }),
}));

function rasterizeCenteredPlaquePng(size, innerSize) {
  const rgba = Buffer.alloc(size * size * 4);
  const margin = Math.floor((size - innerSize) / 2);
  const gSize = PLAQUE_ICON_20.length;
  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      let ch = "K";
      const ix = x - margin;
      const iy = y - margin;
      if (ix >= 0 && ix < innerSize && iy >= 0 && iy < innerSize) {
        const gx = Math.floor((ix * gSize) / innerSize);
        const gy = Math.floor((iy * gSize) / innerSize);
        ch = PLAQUE_ICON_20[gy][gx];
      }
      const [r, g, b, a] = PALETTE[ch] ?? PALETTE.K;
      const offset = (y * size + x) * 4;
      rgba[offset] = r;
      rgba[offset + 1] = g;
      rgba[offset + 2] = b;
      rgba[offset + 3] = a;
    }
  }
  return encodePng(size, size, rgba);
}

const svgBuf = Buffer.from(buildPixelSvg(), "utf8");
writeOut("assets/routine.ico", encodeIco(appIcoPngs));
writeOut("assets/routine-tray.ico", encodeIco(trayIcoPngs));
writeOut("assets/routine.png", rasterizeGridPng(PLAQUE_ICON_20, 256));
writeOut("assets/routine.svg", svgBuf);
writeOut("assets/tray-light.png", rasterizeGridPng(TRAY_R_16, 64, { outline: true }));
writeOut("public/brand/apple-touch-icon.png", rasterizeGridPng(PLAQUE_ICON_20, 180));
writeOut("public/brand/icon-192.png", rasterizeCenteredPlaquePng(192, 160));
writeOut("public/brand/icon-512.png", rasterizeCenteredPlaquePng(512, 440));
writeOut("public/brand/routine-symbol.svg", svgBuf);

console.log("Generated Routine 16-bit gothic R assets (Krono-framed).");
