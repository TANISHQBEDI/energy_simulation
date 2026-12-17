import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // Send API calls to the C# app, so the browser sees a single website.
    proxy: { '/days': 'http://localhost:5143' },
  },
})
