import { memo, useEffect, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** The longest side of a picture that is sent. The server works on less. */
const LONGEST = 1200;

/** The device's camera with one button. The picture goes to the server and nowhere else; nothing is kept on the device. */
const CameraView = memo(function CameraView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const [onShotId, onProblemId] = [text(props['onShotId']), text(props['onProblemId'])];
  const videoRef = useRef<HTMLVideoElement>(null);
  const [isReady, setIsReady] = useState(false);
  const [isSent, setIsSent] = useState(false);
  const problem = text(props['problem']);
  const [problemSeen, setProblemSeen] = useState(problem);

  // A picture that was refused can be followed by another one. The server clears the reason with every picture, so the same reason twice is seen twice
  if (problem !== problemSeen) {
    setProblemSeen(problem);
    if (problem) setIsSent(false);
  }

  const problemRef = useRef(() => undefined as void);

  useEffect(() => {
    problemRef.current = () => {
      if (onProblemId) context.dispatchAction(onProblemId, '');
    };
  });

  useEffect(() => {
    let stream: MediaStream | null = null;
    let isGone = false;

    if (!navigator.mediaDevices?.getUserMedia) {
      problemRef.current();
      return;
    }

    navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 1280 }, height: { ideal: 960 } }, audio: false }).then(
      (opened) => {
        stream = opened;
        // The dialog may have closed while the browser asked for the camera
        if (isGone || !videoRef.current) {
          opened.getTracks().forEach((track) => track.stop());
          return;
        }
        videoRef.current.srcObject = opened;
        videoRef.current.play().then(
          () => setIsReady(true),
          () => problemRef.current(),
        );
      },
      () => problemRef.current(),
    );

    return () => {
      isGone = true;
      stream?.getTracks().forEach((track) => track.stop());
    };
  }, []);

  const shoot = () => {
    const video = videoRef.current;
    if (!video || !isReady || isSent || !onShotId || video.videoWidth === 0) return;
    const scale = Math.min(1, LONGEST / Math.max(video.videoWidth, video.videoHeight));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(video.videoWidth * scale);
    canvas.height = Math.round(video.videoHeight * scale);
    canvas.getContext('2d')!.drawImage(video, 0, 0, canvas.width, canvas.height);
    setIsSent(true);
    context.dispatchAction(onShotId, canvas.toDataURL('image/jpeg', 0.9));
  };

  return (
    <div className={`doodle-camera ${className ?? ''}`}>
      <video ref={videoRef} playsInline muted aria-label={text(props['content'])} />
      {problem ? (
        <p className="doodle-camera-hint doodle-refused" role="alert">
          {problem}
        </p>
      ) : (
        <p className="doodle-camera-hint">{isReady ? 'Show the whole sheet' : 'Opening the camera'}</p>
      )}
      <button type="button" className="doodle-shutter" aria-label="Take the picture" onClick={shoot} disabled={!isReady || isSent} />
    </div>
  );
});

export function createCameraResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'doodle-camera' ? CameraView : undefined);
}
