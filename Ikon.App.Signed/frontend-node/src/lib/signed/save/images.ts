/** A picture that a canvas can draw. */
export async function loadImage(url: string): Promise<HTMLImageElement> {
  const image = new Image();
  // Pictures of a card come from another address, and a canvas may be used only with ones that allow it
  image.crossOrigin = 'anonymous';
  image.src = url;
  await image.decode();
  return image;
}

export async function imageOf(bytes: Uint8Array): Promise<HTMLImageElement> {
  const url = URL.createObjectURL(new Blob([bytes.slice()], { type: 'image/jpeg' }));
  try {
    return await loadImage(url);
  } finally {
    URL.revokeObjectURL(url);
  }
}

/** Makes a photo small enough to send. What the camera wrote about the place and the time is left out on the way. */
export async function shrinkPhoto(file: File, longest = 900): Promise<Uint8Array> {
  const picture = await createImageBitmap(file, { imageOrientation: 'from-image' });
  const scale = Math.min(1, longest / Math.max(picture.width, picture.height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(picture.width * scale);
  canvas.height = Math.round(picture.height * scale);
  canvas.getContext('2d')!.drawImage(picture, 0, 0, canvas.width, canvas.height);
  picture.close();
  const blob = await new Promise<Blob | null>((done) => canvas.toBlob(done, 'image/jpeg', 0.86));
  if (!blob) throw new Error('The photo could not be read');
  return new Uint8Array(await blob.arrayBuffer());
}
