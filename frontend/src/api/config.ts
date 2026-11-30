// 生产环境默认同源请求；显式空字符串也表示同源，Compose 仍可传入独立 API 地址。
// VITE_ 配置会进入浏览器，只放公开地址，不放密码；多个 API 模块共用同一地址。
export const apiUrl = (import.meta.env.VITE_API_URL?.trim() ?? (import.meta.env.PROD ? '' : 'http://localhost:5000')).replace(/\/+$/, '')
