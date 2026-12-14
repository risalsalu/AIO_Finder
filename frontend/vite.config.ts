import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import path from 'path'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: { proxy: { '/api': { target: process.env.AIO_DEV_API_URL || 'http://localhost:5000', changeOrigin: true } } },
  preview: { proxy: { '/api': { target: process.env.AIO_DEV_API_URL || 'http://localhost:5000', changeOrigin: true } } },
  resolve: {
    alias: {
      '@': path.resolve(__dirname, './src'),
    },
  },
})
