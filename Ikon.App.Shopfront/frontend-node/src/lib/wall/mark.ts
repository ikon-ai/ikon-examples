const XMP = `http://ns.adobe.com/xap/1.0/\0<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:Iptc4xmpExt="http://iptc.org/std/Iptc4xmpExt/2008-02-29/" Iptc4xmpExt:DigitalSourceType="http://cv.iptc.org/newscodes/digitalsourcetype/compositeWithTrainedAlgorithmicMedia"/></rdf:RDF></x:xmpmeta>`;

/** Writes into a JPEG that a part of the picture was made by AI, in the way that picture sites read it. */
export function markAsMade(jpeg: Blob): Blob {
  const text = new TextEncoder().encode(XMP);
  const length = text.length + 2;
  return new Blob([jpeg.slice(0, 2), Uint8Array.of(0xff, 0xe1, length >> 8, length & 255), text, jpeg.slice(2)], { type: 'image/jpeg' });
}
