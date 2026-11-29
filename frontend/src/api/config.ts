// VITE_ 配置会进入浏览器，只放公开地址，不放密码；多个 API 模块共用同一地址。
export const apiUrl = (import.meta.env.VITE_API_URL?.trim() || 'http://localhost:5000').replace(/\/+$/, '')
