// The browser decodes the picture (JPEG, PNG, WebP...): returns its pixels scaled to width x height, as RGBA bytes.
export async function readPixels(url, width, height) {
    const bitmap = await createImageBitmap(await (await fetch(url)).blob());
    const canvas = new OffscreenCanvas(width, height);
    const context = canvas.getContext("2d");
    context.drawImage(bitmap, 0, 0, width, height);
    bitmap.close();
    return new Uint8Array(context.getImageData(0, 0, width, height).data.buffer);
}
