const TABLE = Uint32Array.from({ length: 256 }, (_, n) => {
  for (let k = 0; k < 8; k++) n = n & 1 ? (n >>> 1) ^ 0xedb88320 : n >>> 1;
  return n >>> 0;
});

function crc(bytes: Uint8Array): number {
  let sum = 0xffffffff;
  for (const byte of bytes) sum = (TABLE[(sum ^ byte) & 255] ?? 0) ^ (sum >>> 8);
  return (sum ^ 0xffffffff) >>> 0;
}

/** Puts files into one zip without packing them, because pictures and films are packed already. */
export async function zip(files: { name: string; blob: Blob }[]): Promise<Blob> {
  const parts: BlobPart[] = [];
  const list: BlobPart[] = [];
  let at = 0;
  let listed = 0;
  for (const { name, blob } of files) {
    const bytes = new Uint8Array(await blob.arrayBuffer());
    const path = new TextEncoder().encode(name);
    const head = new DataView(new ArrayBuffer(26));
    // Version 2.0, names in UTF-8, stored, the first day a zip can have
    [20, 0x800, 0, 0, 0x21].forEach((value, i) => head.setUint16(i * 2, value, true));
    head.setUint32(10, crc(bytes), true);
    head.setUint32(14, bytes.length, true);
    head.setUint32(18, bytes.length, true);
    head.setUint16(22, path.length, true);
    parts.push(Uint8Array.of(0x50, 0x4b, 3, 4), head.buffer, path, bytes);
    const tail = new DataView(new ArrayBuffer(14));
    tail.setUint32(10, at, true);
    list.push(Uint8Array.of(0x50, 0x4b, 1, 2, 20, 0), head.buffer, tail.buffer, path);
    at += 30 + path.length + bytes.length;
    listed += 46 + path.length;
  }
  const end = new DataView(new ArrayBuffer(18));
  end.setUint16(4, files.length, true);
  end.setUint16(6, files.length, true);
  end.setUint32(8, listed, true);
  end.setUint32(12, at, true);
  return new Blob([...parts, ...list, Uint8Array.of(0x50, 0x4b, 5, 6), end.buffer], { type: 'application/zip' });
}
