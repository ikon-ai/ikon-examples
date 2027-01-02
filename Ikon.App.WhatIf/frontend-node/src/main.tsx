import '@ikonai/sdk-react-ui/fonts/ikon-fonts.css';
import '@ikonai/sdk-react-ui/theme/ikon-tokens.css';
import '@ikonai/sdk-react-ui/theme/ikon-surface.css';
import '@ikonai/sdk-react-ui/theme/ikon-app.css';
import '@ikonai/sdk-react-ui/theme/ikon-auth.css';
import './main.css';

import { createRoot } from 'react-dom/client';
import App from './app';
import { enterRoom } from './lib/place';

// Before the app connects, because the room decides which business it opens
enterRoom();

createRoot(document.getElementById('root')!).render(<App />);
