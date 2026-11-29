import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// 固定开发端口，保持与后端 CORS 允许的来源一致。
export default defineConfig({
  plugins: [react()],
  server: { host: 'localhost', port: 5173, strictPort: true },
})
