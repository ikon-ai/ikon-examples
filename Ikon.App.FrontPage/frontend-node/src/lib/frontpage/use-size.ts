import { type RefObject, useEffect, useRef, useState } from 'react';

export function useSize(): [RefObject<HTMLDivElement | null>, number, number] {
  const boxRef = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState<[number, number]>([0, 0]);
  useEffect(() => {
    if (!boxRef.current) return;
    const observer = new ResizeObserver(([entry]) => setSize([Math.round(entry.contentRect.width), Math.round(entry.contentRect.height)]));
    observer.observe(boxRef.current);
    return () => observer.disconnect();
  }, []);
  return [boxRef, size[0], size[1]];
}
