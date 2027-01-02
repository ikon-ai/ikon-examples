import { memo, useMemo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

/** The depths of a dive as a line, with its best and worst moment marked. */
const ProfileNode = memo(function ProfileNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const profileText = String(node?.props?.profile ?? '');
  const marksText = String(node?.props?.marks ?? '[]');
  const profile = useMemo(() => profileText.split(' ').filter(Boolean).map(Number), [profileText]);
  const marks = useMemo(() => JSON.parse(marksText) as number[][], [marksText]);
  if (profile.length < 2) return null;
  const deepest = Math.max(60, ...profile) * 1.1;
  const seconds = (profile.length - 1) * 5;
  const [w, h] = [600, 200];
  const x = (s: number) => (Math.min(s, seconds) / seconds) * w;
  const y = (d: number) => 12 + (d / deepest) * (h - 24);
  const line = profile.map((d, i) => `${x(i * 5).toFixed(1)},${y(d).toFixed(1)}`).join(' ');
  return (
    <svg viewBox={`0 0 ${w} ${h}`} role="img" aria-label={`The depth of the dive over time, down to ${Math.round(Math.max(...profile))} metres`} style={{ width: '100%', borderRadius: 20, background: 'linear-gradient(#3CC6DE, #0F6F8F 55%, #06283A)' }}>
      <polygon points={`0,${y(0)} ${line} ${w},${y(0)}`} fill="#FBF3DF" opacity="0.18" />
      <polyline points={line} fill="none" stroke="#FBF3DF" strokeWidth="4" strokeLinejoin="round" strokeLinecap="round" />
      {marks.map(([at, depth, isGood]) => (
        <circle key={`${at}-${isGood}`} cx={Math.min(w - 12, Math.max(12, x(at)))} cy={y(depth)} r="9" fill={isGood ? '#1F9D8B' : '#E2452F'} stroke="#FBF3DF" strokeWidth="3" />
      ))}
    </svg>
  );
});

export function createProfileResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'deepsix-profile' ? ProfileNode : undefined);
}
