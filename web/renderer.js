// Draws a frame on a canvas: one monospace glyph per cell, coloured by name. Mods may give any CSS
// colour name; a few names are the game's own.

const named = {
  floor: '#3B4B5C',
  wall: '#9C8E7A',
  door: '#C08A4E',
  stairs: '#F6C9A0',
  dim: '#2E3D4D',
  white: '#F2F5F7',
  brown: '#B07A4A',
  silver: '#C9D3DC',
  lime: '#9BE564',
};

const font = '"JetBrains Mono", "Cascadia Mono", Consolas, monospace';

export function createRenderer(canvas) {
  const context = canvas.getContext('2d');
  let last = null;

  function draw(frame) {
    last = frame;
    const box = canvas.parentElement.getBoundingClientRect();
    const scale = window.devicePixelRatio || 1;
    // Cells are 0.6 em wide and 1 em tall; fit the map to the width given and most of the window's height.
    const fitWidth = box.width / (frame.width * 0.6);
    const fitHeight = (window.innerHeight * 0.6) / frame.height;
    const size = Math.max(8, Math.floor(Math.min(fitWidth, fitHeight, 24)));
    const cellWidth = size * 0.6;
    canvas.style.width = `${Math.ceil(cellWidth * frame.width)}px`;
    canvas.style.height = `${size * frame.height}px`;
    canvas.width = Math.ceil(cellWidth * frame.width * scale);
    canvas.height = Math.ceil(size * frame.height * scale);
    context.setTransform(scale, 0, 0, scale, 0, 0);
    context.fillStyle = '#121B24';
    context.fillRect(0, 0, cellWidth * frame.width, size * frame.height);
    context.font = `${size * 0.9}px ${font}`;
    context.textBaseline = 'middle';
    context.textAlign = 'center';
    for (let y = 0; y < frame.height; y++) {
      const row = frame.cells[y];
      const colours = frame.colours[y];
      for (let x = 0; x < frame.width; x++) {
        const glyph = row[x];
        if (glyph === ' ') continue;
        context.fillStyle = named[colours[x]] ?? colours[x] ?? named.white;
        context.fillText(glyph, x * cellWidth + cellWidth / 2, y * size + size / 2);
      }
    }
  }

  window.addEventListener('resize', () => last && draw(last));
  return { draw };
}
