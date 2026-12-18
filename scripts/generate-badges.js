const fs = require("node:fs");
const path = require("node:path");
const zlib = require("node:zlib");

// Mini encoder PNG RGBA usando apenas node:zlib
function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i++) {
    c ^= buf[i];
    for (let k = 0; k < 8; k++) c = (c >>> 1) ^ (c & 1 ? 0xedb88320 : 0);
  }
  return (c ^ 0xffffffff) >>> 0;
}

function pngChunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const t = Buffer.from(type, "ascii");
  const crcBuf = Buffer.concat([t, data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(crcBuf), 0);
  return Buffer.concat([len, t, data, crc]);
}

function encodePng(width, height, rgba) {
  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8; // bit depth
  ihdr[9] = 6; // RGBA
  ihdr[10] = 0;
  ihdr[11] = 0;
  ihdr[12] = 0;

  const stride = width * 4;
  const raw = Buffer.alloc((stride + 1) * height);
  for (let y = 0; y < height; y++) {
    raw[y * (stride + 1)] = 0;
    rgba.copy(raw, y * (stride + 1) + 1, y * stride, (y + 1) * stride);
  }
  const idat = zlib.deflateSync(raw, { level: 9 });
  return Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    pngChunk("IHDR", ihdr),
    pngChunk("IDAT", idat),
    pngChunk("IEND", Buffer.alloc(0)),
  ]);
}

function hexToRgba(hex) {
  if (!hex || hex === ".") return [0, 0, 0, 0];
  const clean = hex.replace("#", "");
  const r = parseInt(clean.slice(0, 2), 16);
  const g = parseInt(clean.slice(2, 4), 16);
  const b = parseInt(clean.slice(4, 6), 16);
  const a = clean.length === 8 ? parseInt(clean.slice(6, 8), 16) : 255;
  return [r, g, b, a];
}

// Helper: gera silhueta simétrica/pixel-grid 24x24 a partir de matriz 24x24 e adiciona contorno automático onde usar 'k'
function renderSprite(rows, palette, addAutoOutline = true) {
  const size = 24;
  const grid = Array.from({ length: size }, (_, y) => {
    const row = (rows[y] || "").padEnd(size, ".").slice(0, size);
    return row.split("");
  });

  // Se addAutoOutline, pixels '.' adjacentes a pixels coloridos viram 'k' (contorno escuro)
  const finalGrid = grid.map((r) => [...r]);
  if (addAutoOutline) {
    for (let y = 0; y < size; y++) {
      for (let x = 0; x < size; x++) {
        if (grid[y][x] !== ".") continue;
        const n = [
          y > 0 ? grid[y - 1][x] : ".",
          y < size - 1 ? grid[y + 1][x] : ".",
          x > 0 ? grid[y][x - 1] : ".",
          x < size - 1 ? grid[y][x + 1] : ".",
        ];
        if (n.some((ch) => ch !== "." && ch !== "k")) {
          finalGrid[y][x] = "k";
        }
      }
    }
  }

  const rgba = Buffer.alloc(size * size * 4);
  const lockedRgba = Buffer.alloc(size * size * 4);
  const fullPal = { k: "#0a0e18", ...palette };

  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const ch = finalGrid[y][x];
      const idx = (y * size + x) * 4;
      if (ch === ".") continue;
      const [r, g, b, a] = hexToRgba(fullPal[ch] || "#ff00ff");
      rgba[idx] = r;
      rgba[idx + 1] = g;
      rgba[idx + 2] = b;
      rgba[idx + 3] = a;

      // Versão silhueta misteriosa ("Quem é esse monstro?")
      const isEdge =
        ch === "k" ||
        y === 0 ||
        y === size - 1 ||
        x === 0 ||
        x === size - 1 ||
        finalGrid[y - 1][x] === "." ||
        finalGrid[y + 1][x] === "." ||
        finalGrid[y][x - 1] === "." ||
        finalGrid[y][x + 1] === ".";
      const [lr, lg, lb, la] = hexToRgba(isEdge ? "#2f3a59" : "#171e30");
      lockedRgba[idx] = lr;
      lockedRgba[idx + 1] = lg;
      lockedRgba[idx + 2] = lb;
      lockedRgba[idx + 3] = la;
    }
  }

  // Adiciona pequeno "?" discreto no centro da silhueta bloqueada apenas onde há preenchimento interno
  const qMarks = [
    [11, 8], [12, 8], [13, 9], [12, 10], [12, 11], [12, 13],
  ];
  for (const [qx, qy] of qMarks) {
    if (finalGrid[qy]?.[qx] && finalGrid[qy][qx] !== "." && finalGrid[qy][qx] !== "k") {
      const idx = (qy * size + qx) * 4;
      const [qr, qg, qb, qa] = hexToRgba("#586891");
      lockedRgba[idx] = qr;
      lockedRgba[idx + 1] = qg;
      lockedRgba[idx + 2] = qb;
      lockedRgba[idx + 3] = qa;
    }
  }

  return { size, rgba, lockedRgba };
}

function scaleNearest(srcRgba, srcSize, scale) {
  const dstSize = srcSize * scale;
  const out = Buffer.alloc(dstSize * dstSize * 4);
  for (let y = 0; y < dstSize; y++) {
    const sy = Math.floor(y / scale);
    for (let x = 0; x < dstSize; x++) {
      const sx = Math.floor(x / scale);
      const sIdx = (sy * srcSize + sx) * 4;
      const dIdx = (y * dstSize + x) * 4;
      out[dIdx] = srcRgba[sIdx];
      out[dIdx + 1] = srcRgba[sIdx + 1];
      out[dIdx + 2] = srcRgba[sIdx + 2];
      out[dIdx + 3] = srcRgba[sIdx + 3];
    }
  }
  return { width: dstSize, height: dstSize, rgba: out };
}

// 16 Monstrinhos & Criaturas 32-bit em matrizes 24x24
const BADGES = {
  // 1. Q1: Brasinha Solar (Fogo)
  q1: {
    pal: {
      y: "#ffe478", // chama topo / brilho
      o: "#ff9933", // chama laranja
      r: "#e84a3c", // corpo vermelho
      d: "#9c2824", // sombra corpo
      c: "#ffe8c2", // barriga
      e: "#12151f", // olho preto
      w: "#ffffff", // brilho olho
    },
    rows: [
      "...........yy...........",
      "..........yyyy..........",
      ".........yoooy..........",
      "........yooooy..y.......",
      ".......yorrrro.yo.......",
      "......yorrrrrroy........",
      "......orrrrrrrro........",
      ".....orrrrrrrrrro.......",
      ".....orrewrrwerro.......",
      ".....orreerreeero.......",
      ".....orrrrrrrrrro.......",
      "......orrrccrrro........",
      "......drccccccrd........",
      ".....ddrccccccrdd.......",
      "....ddrrccccccrrdd......",
      "....ddrrccccccrrdd......",
      ".....drrrccccrrrd.......",
      "......drrrrrrrrd........",
      "......drrddddrrd........",
      "......ddd....ddd........",
      "......ddd....ddd........",
      ".....dddd....dddd.......",
      "........................",
      "........................",
    ],
  },

  // 2. Q2: Espírito de Outono (Cogumelo/Folha Dourada)
  q2: {
    pal: {
      g: "#78c850", // folha topo
      h: "#a8e878", // brilho folha
      a: "#e8842c", // chapéu laranja
      b: "#b8521c", // sombra chapéu
      s: "#ffcf66", // pintas chapéu
      c: "#f6e5c3", // corpo creme
      d: "#cbb18a", // sombra corpo
      e: "#141824", // olho
      w: "#ffffff",
    },
    rows: [
      "...........hh...........",
      "..........hgg...........",
      "..........gg............",
      "........aaaaaa..........",
      "......aassssssaa........",
      ".....aaasaaaaasaa.......",
      "....aaasaasaaaaaab......",
      "...aaaasaaaaaaaaabb.....",
      "...aaaaaaaaaaaaaabb.....",
      "...bbbbbbbbbbbbbbbb.....",
      ".....ddccccccccdd.......",
      ".....dccccccccccd.......",
      ".....dccewccweccd.......",
      ".....dcceecceeccd.......",
      ".....dccccccccccd.......",
      "......dccccccccd........",
      ".....ddccccccccdd.......",
      ".....dccccccccccd.......",
      "......ddccccccdd........",
      ".......ddd..ddd.........",
      ".......ddd..ddd.........",
      "......dddd..dddd........",
      "........................",
      "........................",
    ],
  },

  // 3. Q3: Golem de Gelo (Inverno/Cristal)
  q3: {
    pal: {
      i: "#d8f8ff", // gelo brilho
      c: "#66d9ff", // cristal ciano
      b: "#2a84cc", // azul médio
      d: "#1c4a82", // sombra escura
      v: "#aef6ff", // visor brilhante
      e: "#ffffff",
    },
    rows: [
      ".......ii......ii.......",
      ".......ic......ci.......",
      "......iccc....ccci......",
      "......iccccccccccbi.....",
      ".....iccccccccccccbb....",
      "....icccddddddddccbb....",
      "....iccddvvvvvvddcbb....",
      "....iccddvevvevddcbb....",
      "....iccddddddddddcbb....",
      "...iiiccccccccccccbbb...",
      "..iicccccccccccccccbbb..",
      "..icccbccccccccbbccbbb..",
      "..iccb.bccccccb..bcbbb..",
      "..icb..bccccccb...bcbd..",
      "..dd...bdddddddb...ddd..",
      ".......bdddddddb........",
      ".......bb....bbb........",
      ".......bb....bbb........",
      "......dbb....bbd........",
      "......ddd....ddd........",
      ".....dddd....dddd.......",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 4. Q4: Faísca Verde (Primavera/Elétrico)
  q4: {
    pal: {
      y: "#ffe94f", // raio amarelo
      h: "#b8ff9e", // brilho verde
      g: "#4ee882", // corpo verde
      d: "#1d9c52", // sombra verde
      e: "#101622",
      w: "#ffffff",
    },
    rows: [
      "......yy........yy......",
      ".......yy......yy.......",
      "........yg....gy........",
      ".......hhhhhhhhhh.......",
      "......hggggggggggh......",
      ".....hggggggggggggd.....",
      ".....hgggewggggwegd.....",
      ".....hgggeeggggeegd.....",
      ".....hgggygggggyggd.....",
      ".....gggggggggggggd.....",
      "......ggghhhhhgggd......",
      ".....hggghyyyyhgggd.....",
      "....hggggghyyhgggggd....",
      "....dggggggggggggggd....",
      ".....ddddggggggdddd.....",
      "........dggggggd........",
      ".......ddgddddgdd.......",
      ".......ddd....ddd.......",
      "......dddd....dddd......",
      "......y..y....y..y......",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 5. S5: Filhote no Ovo (5 dias)
  s5: {
    pal: {
      h: "#9effb8",
      g: "#4be37f",
      d: "#1e994f",
      s: "#f4f6fc", // casca ovo
      t: "#b8c4de", // sombra casca
      e: "#121622",
      w: "#ffffff",
      p: "#ff85a1", // bochecha
    },
    rows: [
      "........................",
      "........................",
      ".........hhhhhh.........",
      "........hggggggh........",
      ".......hggggggggd.......",
      "......hggewggweegd......",
      "......hggeegggeegd......",
      "......hggpggggpggd......",
      "......ddddggggdddd......",
      ".....ss..ssssss..ss.....",
      "....ssssssstssssssst....",
      "....ssssssssssssssst....",
      "....ssssstttssssssst....",
      ".....ssssssssssssst.....",
      ".....sssstttttsssst.....",
      "......ssssssssssst......",
      ".......stttttttst.......",
      "........stttttts........",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 6. S10: Monstrinho Atleta c/ Faixa (10 dias)
  s10: {
    pal: {
      h: "#8effad",
      g: "#3bd96c",
      d: "#188a3e",
      r: "#ff4f5e", // faixa vermelha
      b: "#b82234",
      e: "#101420",
      w: "#ffffff",
    },
    rows: [
      "........................",
      "........hhhhhhhh........",
      ".......hggggggggh.......",
      "......hggggggggggd......",
      "......rrrrrrrrrrrr..rr..",
      ".....rrrrrrrrrrrrr.rbb..",
      "......bbbbbbbbbbbb..b...",
      "......gggewggweegd......",
      "......gggeeggeeegd......",
      "......ggggggggggggd.....",
      ".....hggggghhhgggggd....",
      "....hgggggggggggggggd...",
      "....dggdggggggggdgggd...",
      "....ddd.dggggggd.ddd....",
      "........dggggggd........",
      "........dgddddgd........",
      ".......ddd....ddd.......",
      ".......ddd....ddd.......",
      "......dddd....dddd......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 7. S21: Guerreiro Forjado (21 dias)
  s21: {
    pal: {
      r: "#ff4757", // penacho
      b: "#a81d2c",
      l: "#dce4f7", // aço claro
      m: "#8b9ab8", // aço médio
      d: "#4b5875", // aço escuro
      v: "#63ff9b", // olho neon no elmo
      g: "#ffd359", // detalhe dourado
    },
    rows: [
      ".........rrrrr..........",
      "........rrrrrrr.........",
      ".......rrrrrbbbb........",
      "........lllllll.........",
      ".......llllllllm........",
      "......lllmmmmmmmd.......",
      "......llmdvvvvdmmd......",
      "......llmdvddvdmmd......",
      "......llmdggggdmmd......",
      ".....mmmddddddddmmm.....",
      "....llllllggggllllmm....",
      "....lmmmmggggggmmmmd....",
      "....dmmmmdmmmmmmddmd....",
      "....dddd.dmmmmmd.ddd....",
      ".........dgmmmgd........",
      "........dmmdddmm........",
      "........dmd...dmd.......",
      ".......ddmd...dmdd......",
      "......dddd.....dddd.....",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 8. S30: Dragão Lendário Dourado (30 dias)
  s30: {
    pal: {
      y: "#fff078", // chifre / brilho
      g: "#ffb830", // escamas douradas
      o: "#d97714", // sombra âmbar
      d: "#8f3f0a", // sombra profunda
      w: "#ffe4a8", // asa interna / peito
      e: "#ff334b", // olho rubi
    },
    rows: [
      ".....y............y.....",
      ".....yy..........yy.....",
      "......yg........gy......",
      "......gggggggggggg......",
      "..y...ggggeeeggegg......",
      "..yw..gggggggggggg......",
      ".yyww.gggggggggggd......",
      ".ygwwggwwwwggggddd......",
      ".yggwwgwwwwggggg........",
      ".ddggggwwwwgggggd.......",
      "..ddgggwwwwgggggd.......",
      "...ddggwwwwggggd........",
      "....dddwwwwgggd.........",
      "......dgggggggd.........",
      ".....dggdddddggd........",
      ".....dgd.....dgd........",
      "....ddgd.....dgdd.......",
      "...yydd.......ddyy......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 9. V1: Monstrinho do Haltere (1º Treino)
  v1: {
    pal: {
      m: "#c0d0eb", // metal haltere
      s: "#667799", // barra haltere
      h: "#9e8cff", // brilho roxo-ciano
      p: "#715cff", // corpo monstrinho
      d: "#4735ba", // sombra corpo
      e: "#101420",
      w: "#ffffff",
      c: "#69ff9c", // detalhe energia
    },
    rows: [
      ".mm..................mm.",
      ".mmssssssssssssssssssmm.",
      ".ms..................sm.",
      "..m.....hhhhhhhh.....m..",
      "..p....hpppppppph....p..",
      "..pp...ppewppwepp...pp..",
      "...pp..ppeepppepp..pp...",
      "....pp.pppppppppp.pp....",
      ".....ppppppccpppppp.....",
      "......dppppccppppd......",
      "......dppppppppppd......",
      ".......dppppppppd.......",
      ".......dppppppppd.......",
      ".......ddppddppdd.......",
      ".......ddd....ddd.......",
      "......dddd....dddd......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 10. V10: Golem de Ferro (10 Treinos)
  v10: {
    pal: {
      l: "#dbe5f5",
      m: "#8797b3",
      d: "#4b5973",
      g: "#62ff9a", // núcleo verde
      e: "#101622",
      y: "#a8ffcb",
    },
    rows: [
      ".......llllllllll.......",
      "......lmmmmmmmmmmd......",
      "......lmmeemmmeemd......",
      "......lmmggmmggmmd......",
      "....lllmmmmmmmmmmdll....",
      "...llllmmmmmmmmmmdlll...",
      "...lmmmmmmgyygmmmmmml...",
      "...lmmmmmggeeggmmmmmd...",
      "...dmmmmmmgyygmmmmmmd...",
      "...dmmmddmmmmmmddmmmd...",
      "...ddmd..dmmmmd..dmdd...",
      ".........dmmmmd.........",
      "........dmddddmd........",
      "........dmd..dmd........",
      ".......ddmd..dmdd.......",
      "......dddd....dddd......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 11. V50: Titã Dourado (50 Treinos)
  v50: {
    pal: {
      y: "#fff394",
      g: "#ffc336",
      o: "#c97912",
      d: "#7a4006",
      c: "#66f2ff", // gema ciano
      e: "#ffffff",
    },
    rows: [
      "........y..yy..y........",
      "........yyyyyyyy........",
      ".......yggggggggo.......",
      ".......ggeeeggeeo.......",
      ".....yyggggggggggyy.....",
      "....yyygggccccgggyyy....",
      "...yygggggceecgggggyo...",
      "...ggooggccccccggoogo...",
      "...ggo.dggggggggd.ogo...",
      "...dd..dggggggggd..dd...",
      ".......ddggggggdd.......",
      "........dggddggd........",
      "........dgo..ogd........",
      ".......ddgd..dgdd.......",
      "......dddd....dddd......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 12. Cycle: Mimic/Baú Coroado Épico (Ciclo Fechado)
  cycle: {
    pal: {
      y: "#ffea70", // ouro claro
      g: "#f2a922", // ouro
      w: "#8c4b27", // madeira baú
      d: "#572a13", // sombra madeira
      p: "#b84dff", // joia mágica
      v: "#63ff9b", // olho brilhante
      e: "#101420",
    },
    rows: [
      ".......y..yyyy..y.......",
      ".......yyyyyyyyyy.......",
      "........ggpggpgg........",
      "......gggggggggggg......",
      ".....ggggwwwwwwgggg.....",
      "....ggwwwwwwwwwwwwgg....",
      "....ggwwwwwyywwwwwgg....",
      "....ggwwweevveewwwgg....",
      "....ggwwweevveewwwgg....",
      "....gggggggyyggggggg....",
      "....ggddddddddddddgg....",
      "....ggdwwwwwwwwwwdgg....",
      "....ggdwwwwwwwwwwdgg....",
      ".....ddwwwwwwwwwwdd.....",
      "......dddddddddddd......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 13. W1: Gotinha Viva (1º Dia Hidratação)
  w1: {
    pal: {
      h: "#d4f7ff", // brilho branco-gelo
      c: "#4fd8ff", // azul claro
      b: "#1d9be0", // azul médio
      d: "#145ea3", // sombra
      e: "#0f172a",
      w: "#ffffff",
      p: "#ff8fb1",
    },
    rows: [
      "...........cc...........",
      "..........chcc..........",
      ".........chhccc.........",
      "........chcccccc........",
      ".......chcccccccc.......",
      "......chcccccccccc......",
      "......ccccccccccccb.....",
      ".....cccccewccwecccb....",
      ".....ccccceecceecccb....",
      ".....cccpcccccccpccb....",
      ".....ccccccccccccccb....",
      ".....bccccccccccccdb....",
      "......bccccccccccdd.....",
      "......dbccccccccdd......",
      ".......ddccccccdd.......",
      "........dddddddd........",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 14. W5: Axolote Aquático (5d Hidratação)
  w5: {
    pal: {
      r: "#ff5c93", // brânquias rosa
      l: "#ffc2d9", // corpo rosa claro
      p: "#ff8ab8", // corpo rosa médio
      d: "#cc5288", // sombra
      c: "#5ce6ff", // detalhe água
      e: "#121626",
      w: "#ffffff",
    },
    rows: [
      "........................",
      "...rr..............rr...",
      "..rrp...llllllll...prr..",
      "...rrpppllllllllppprr...",
      "..rrppppllllllllpppprr..",
      "...ddpppewlllwepppdd....",
      ".....pppeelleeeeppp.....",
      ".....ppllllllllllpp.....",
      "......ddllllllllldd.....",
      ".......plllccclllp......",
      "......pplllccclllpp.....",
      ".....ddplllllllllpdd....",
      ".......dppddddppd.......",
      ".......ddd....ddd..cc...",
      "......dddd....dddd.cc...",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 15. W14: Tartaruga Mística (14d Hidratação)
  w14: {
    pal: {
      g: "#4de88a", // pele verde
      d: "#1d8a4b", // sombra pele
      s: "#1c9c94", // casco turquesa
      c: "#72ffef", // runa casco brilhante
      b: "#125c61", // sombra casco
      e: "#101622",
      w: "#ffffff",
    },
    rows: [
      "........................",
      "........ssssssss........",
      "......ssccccccccss......",
      ".....ssccssssssccss.....",
      "....ssscscbbbbscscss....",
      "....ssscsbccccbscsbb....",
      "....bbbssccccccssbbb....",
      "..ggggbbbbbbbbbbbb......",
      ".gggggddddggggdddd......",
      ".ggewwdggggggggggdd.....",
      ".ggeeegggggggggggggd....",
      "..ddggdggggddggggd......",
      "....dddgggg..ggggd......",
      ".......ddd....ddd.......",
      "......dddd....dddd......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },

  // 16. W30: Leviatã das Águas (30d Hidratação)
  w30: {
    pal: {
      y: "#ffd84f", // coroa/crista dourada
      h: "#9ef7ff", // brilho água
      c: "#2ad4ff", // escama ciano
      b: "#1570cc", // escama azul
      d: "#0d3d7d", // sombra profunda
      e: "#fff378", // olho brilhante
    },
    rows: [
      "......y..........y......",
      "......yy..hhhh..yy......",
      ".......yccccccccy.......",
      "......hcccccccccc.......",
      ".....hccceeecceecc......",
      ".....hcccccccccccc......",
      "....hhcccbbbbbbcccd.....",
      "...hhcccbccccccbddd.....",
      "..hhcccb.bccccccb.......",
      "..hcccb..dbccccccd......",
      "..dccd....dbccccccd.....",
      "...dd......dbccccccd....",
      ".......yy...dbcccccd....",
      "......yyhcc..dbccddd....",
      ".....yyhhccccccccd......",
      ".....ddddbbbbdddd.......",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
      "........................",
    ],
  },
};

function centerVertical(rows) {
  const nonEmpty = rows.filter((r) => r.includes(".") ? /[a-zA-Z0-9]/.test(r) : false);
  const topPad = Math.floor((24 - nonEmpty.length) / 2);
  const blank = ".".repeat(24);
  return [
    ...Array.from({ length: topPad }, () => blank),
    ...nonEmpty,
    ...Array.from({ length: Math.max(0, 24 - topPad - nonEmpty.length) }, () => blank),
  ].slice(0, 24);
}

const outDir = path.join(__dirname, "..", "public", "badges");
fs.mkdirSync(outDir, { recursive: true });

const ids = Object.keys(BADGES);
const contactCols = 4;
const cellSize = 96;
const contactW = contactCols * cellSize * 2; // desbloqueado + bloqueado lado a lado
const contactH = Math.ceil(ids.length / contactCols) * cellSize;
const contact = Buffer.alloc(contactW * contactH * 4);
for (let i = 0; i < contact.length; i += 4) {
  contact[i] = 11;
  contact[i + 1] = 15;
  contact[i + 2] = 26;
  contact[i + 3] = 255;
}

ids.forEach((id, idx) => {
  const def = BADGES[id];
  const centered = centerVertical(def.rows);
  const { size, rgba, lockedRgba } = renderSprite(centered, def.pal, true);
  const up = scaleNearest(rgba, size, 4); // 96x96
  const upLocked = scaleNearest(lockedRgba, size, 4); // 96x96

  fs.writeFileSync(path.join(outDir, `${id}.png`), encodePng(up.width, up.height, up.rgba));
  fs.writeFileSync(path.join(outDir, `${id}-locked.png`), encodePng(upLocked.width, upLocked.height, upLocked.rgba));

  // Blit no contact sheet (par desbloqueado | bloqueado)
  const col = idx % contactCols;
  const row = Math.floor(idx / contactCols);
  const ox = col * cellSize * 2;
  const oy = row * cellSize;
  for (let y = 0; y < cellSize; y++) {
    for (let x = 0; x < cellSize; x++) {
      const sIdx = (y * cellSize + x) * 4;
      // unlocked
      const a1 = up.rgba[sIdx + 3] / 255;
      const d1 = ((oy + y) * contactW + (ox + x)) * 4;
      contact[d1] = Math.round(up.rgba[sIdx] * a1 + contact[d1] * (1 - a1));
      contact[d1 + 1] = Math.round(up.rgba[sIdx + 1] * a1 + contact[d1 + 1] * (1 - a1));
      contact[d1 + 2] = Math.round(up.rgba[sIdx + 2] * a1 + contact[d1 + 2] * (1 - a1));
      // locked
      const a2 = upLocked.rgba[sIdx + 3] / 255;
      const d2 = ((oy + y) * contactW + (ox + cellSize + x)) * 4;
      contact[d2] = Math.round(upLocked.rgba[sIdx] * a2 + contact[d2] * (1 - a2));
      contact[d2 + 1] = Math.round(upLocked.rgba[sIdx + 1] * a2 + contact[d2 + 1] * (1 - a2));
      contact[d2 + 2] = Math.round(upLocked.rgba[sIdx + 2] * a2 + contact[d2 + 2] * (1 - a2));
    }
  }
});

const scratchDir = process.env.ROUTINE_CONTACT_DIR;
if (scratchDir) {
  fs.mkdirSync(scratchDir, { recursive: true });
  fs.writeFileSync(path.join(scratchDir, "badges-contact-sheet.png"), encodePng(contactW, contactH, contact));
}

console.log(`Generated ${ids.length * 2} badge PNGs in ${outDir}`);
