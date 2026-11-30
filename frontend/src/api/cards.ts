import { apiUrl } from './config'

// 对应后端 CardResponse；可选学习字段在旧数据中可能为 null。
export interface Card {
  id: number
  deckId: number
  infinitive: string
  present: string
  past: string
  pastParticiple: string
  meaningEn: string
  meaningZh: string
  example: string | null
  exampleZh: string | null
  usage: string | null
  pronunciation: string | null
  pronunciationText: string | null
  pronunciationLanguage: string
  audioUrl: string | null
  frequencyRank: number
  easeFactor: number
  intervalDays: number
  repetitions: number
  dueAt: string
  createdAt: string
}

// 快捷键 1–4 是按钮顺序，实际发送的 SM-2 分数是 1、3、4、5。
export type ReviewQuality = 1 | 3 | 4 | 5

export interface ReviewResponse {
  cardId: number
  repetitions: number
  intervalDays: number
  easeFactor: number
  dueAt: string
}

export async function getDueCards(deckId: number, signal: AbortSignal): Promise<Card[]> {
  const response = await fetch(`${apiUrl}/api/decks/${deckId}/due?limit=20`, { signal })
  if (!response.ok) throw new Error('Unable to load due cards')
  return response.json() as Promise<Card[]>
}

export async function reviewCard(cardId: number, quality: ReviewQuality): Promise<ReviewResponse> {
  // 不自动重试 POST：网络断开时服务端可能已经保存，重复发送会多记一次复习。
  const response = await fetch(`${apiUrl}/api/cards/${cardId}/review`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ quality }),
  })
  if (!response.ok) throw new Error('Unable to confirm the review was saved')
  return response.json() as Promise<ReviewResponse>
}

// URLSearchParams 负责转义丹麦语、中文和特殊字符；搜索规则由后端统一处理。
export async function getCards(deckId: number, search: string, signal: AbortSignal): Promise<Card[]> {
  const query = new URLSearchParams()
  if (search.trim()) query.set('search', search.trim())
  const suffix = query.size > 0 ? `?${query}` : ''
  const response = await fetch(`${apiUrl}/api/decks/${deckId}/cards${suffix}`, { signal })
  if (!response.ok) throw new Error('Unable to load cards')
  return response.json() as Promise<Card[]>
}
