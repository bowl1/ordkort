// 对应后端 DeckResponse；TypeScript 在编译时检查使用这些字段的代码。
export interface Deck {
  id: number
  name: string
  description: string | null
  createdAt: string
  dueCount: number
}

// Vite 将 VITE_ 开头的配置提供给浏览器；这里不能放密码等秘密。
const apiUrl = (import.meta.env.VITE_API_URL?.trim() || 'http://localhost:5000').replace(/\/+$/, '')

export async function getDecks(signal: AbortSignal): Promise<Deck[]> {
  const response = await fetch(`${apiUrl}/api/decks`, { signal })
  // fetch 遇到 404、500 不会自动抛异常，需要检查 HTTP 状态。
  if (!response.ok) throw new Error('无法加载卡组')
  return response.json() as Promise<Deck[]>
}
