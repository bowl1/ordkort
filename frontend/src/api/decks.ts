import { apiUrl } from './config'

// 对应后端 DeckResponse；TypeScript 在编译时检查使用这些字段的代码。
export interface Deck {
  id: number
  name: string
  description: string | null
  createdAt: string
  dueCount: number
}

export async function getDecks(signal: AbortSignal): Promise<Deck[]> {
  const response = await fetch(`${apiUrl}/api/decks`, { signal })
  // fetch 遇到 404、500 不会自动抛异常，需要检查 HTTP 状态。
  if (!response.ok) throw new Error('Unable to load decks')
  return response.json() as Promise<Deck[]>
}
