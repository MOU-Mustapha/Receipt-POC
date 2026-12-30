import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// The API runs on http://localhost:5080 (dotnet run --project src/ReceiptPoc.Api --urls http://localhost:5080).
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    proxy: { '/api': { target: 'http://localhost:5080', changeOrigin: true } },
  },
})
