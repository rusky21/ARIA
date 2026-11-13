export async function validatePhoto(file: File): Promise<void> {
  if (!file.size || file.size > 5 * 1024 * 1024) throw new Error('Лимит фотографии: 5 МиБ.');
  const bytes = new Uint8Array(await file.slice(0, 65536).arrayBuffer());
  const view = new DataView(bytes.buffer);
  let width = 0;
  let height = 0;
  if (/\.png$/i.test(file.name) && bytes.length >= 24 &&
      [137, 80, 78, 71, 13, 10, 26, 10].every((value, index) => bytes[index] === value) &&
      view.getUint32(8) === 13 && view.getUint32(12) === 0x49484452) {
    width = view.getUint32(16);
    height = view.getUint32(20);
  } else if (/\.jpe?g$/i.test(file.name) && bytes[0] === 0xff && bytes[1] === 0xd8) {
    let offset = 2;
    while (offset + 9 < bytes.length) {
      if (bytes[offset] !== 0xff) break;
      const marker = bytes[offset + 1];
      if ([0xc0, 0xc1, 0xc2].includes(marker)) {
        height = view.getUint16(offset + 5);
        width = view.getUint16(offset + 7);
        break;
      }
      const length = view.getUint16(offset + 2);
      if (length < 2) break;
      offset += length + 2;
    }
  }
  if (!width || !height || width > 4096 || height > 4096 || width * height > 12_000_000) {
    throw new Error('Нужен PNG/JPEG до 4096 px по стороне и до 12 Мп с читаемым заголовком.');
  }
}
