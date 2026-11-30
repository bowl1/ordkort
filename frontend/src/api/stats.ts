import { apiUrl } from './config'

// 与后端 StatsResponse 保持一致；统计口径和连续天数都由后端计算。
export interface Stats {
  totalCards: number
  dueCount: number
  reviewedToday: number
  streakDays: number
}

export async function getStats(signal: AbortSignal): Promise<Stats> {
  const response = await fetch(`${apiUrl}/api/stats`, { signal })
  if (!response.ok) throw new Error('Unable to load statistics')
  return response.json() as Promise<Stats>
}
