/** Puts the names on the picture of a jump and hands it over as a file. */
export async function savePhoto(image: Blob, mountain: string, line: string): Promise<void> {
  const picture = await createImageBitmap(image);
  const canvas = document.createElement('canvas');
  canvas.width = picture.width;
  canvas.height = picture.height;
  const pen = canvas.getContext('2d')!;
  pen.drawImage(picture, 0, 0);
  const unit = Math.min(canvas.width, canvas.height) / 100;
  const shade = pen.createLinearGradient(0, canvas.height - unit * 34, 0, canvas.height);
  shade.addColorStop(0, 'rgba(20, 24, 56, 0)');
  shade.addColorStop(1, 'rgba(20, 24, 56, 0.6)');
  pen.fillStyle = shade;
  pen.fillRect(0, canvas.height - unit * 34, canvas.width, unit * 34);
  pen.fillStyle = '#ffffff';
  pen.font = `italic 800 ${unit * 9}px Kanit, sans-serif`;
  pen.fillText(mountain, unit * 5, canvas.height - unit * 11);
  pen.font = `500 ${unit * 4}px Kanit, sans-serif`;
  pen.fillText(line, unit * 5, canvas.height - unit * 5);
  pen.textAlign = 'right';
  pen.font = `italic 800 ${unit * 5}px Kanit, sans-serif`;
  pen.fillText('Powder', canvas.width - unit * 5, canvas.height - unit * 5);
  const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.92));
  if (!blob) return;
  const link = document.createElement('a');
  link.href = URL.createObjectURL(blob);
  link.download = `${mountain.replace(/[^\p{L}\p{N}]+/gu, '-')}.jpg`;
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 10_000);
}
