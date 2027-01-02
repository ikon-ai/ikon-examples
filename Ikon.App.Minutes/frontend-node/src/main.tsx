import '@ikonai/sdk-react-ui/fonts/ikon-fonts.css';
import '@ikonai/sdk-react-ui/theme/ikon-tokens.css';
import '@ikonai/sdk-react-ui/theme/ikon-surface.css';
import '@ikonai/sdk-react-ui/theme/ikon-app.css';
import '@ikonai/sdk-react-ui/theme/ikon-auth.css';
import './main.css';

import { createRoot } from 'react-dom/client';
import App from './app';
import { enterCall } from './lib/minutes/address';

// Before the app connects, because the address decides which call it joins
enterCall();

createRoot(document.getElementById('root')!).render(<App />);
