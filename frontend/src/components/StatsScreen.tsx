import { useEffect, useState } from 'react'
import { getStats, type Stats } from '../api/stats'

interface Props {
  onBack: () => void
}

export default function StatsScreen({ onBack }: Props) {
  const [stats, setStats] = useState<Stats | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(false)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    getStats(controller.signal)
      .then((result) => {
        if (!controller.signal.aborted) setStats(result)
      })
      .catch(() => {
        if (!controller.signal.aborted) setError(true)
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [reload])

  function refresh() {
    setLoading(true)
    setError(false)
    setReload((value) => value + 1)
  }

  // 每次进入页面都会重新请求，不把前端的本轮计数当作数据库统计。
  return (
    <section className="browse-screen" aria-labelledby="stats-title">
      <div className="review-toolbar">
        <button className="back-button" onClick={onBack}>← Back to decks</button>
        <button className="text-button" onClick={refresh} disabled={loading}>Refresh</button>
      </div>
      <div className="review-heading">
        <p className="eyebrow">YOUR LEARNING, AT A GLANCE</p>
        <h1 id="stats-title">Learning statistics</h1>
        <p>Small steps add up. Here is where you are today.</p>
      </div>
      {loading ? (
        <div className="message-panel" role="status">Loading statistics…</div>
      ) : error || !stats ? (
        <div className="message-panel" role="alert">
          <h2>Unable to load statistics</h2><p>Please check your connection and try again.</p>
          <button className="retry-button" onClick={refresh}>Try again</button>
        </div>
      ) : (
        <>
          <dl className="stats-grid" aria-label="Learning totals">
            <div className="stat-card"><dt>Total cards</dt><dd>{stats.totalCards.toLocaleString('en')}</dd><dd className="stat-description">Across all decks.</dd></div>
            <div className="stat-card"><dt>Due now</dt><dd>{stats.dueCount.toLocaleString('en')}</dd><dd className="stat-description">Including overdue cards.</dd></div>
            <div className="stat-card"><dt>Reviews today</dt><dd>{stats.reviewedToday.toLocaleString('en')}</dd><dd className="stat-description">Each saved review counts.</dd></div>
            <div className="stat-card"><dt>Current streak</dt><dd>{stats.streakDays.toLocaleString('en')} <span>{stats.streakDays === 1 ? 'day' : 'days'}</span></dd><dd className="stat-description">Consecutive days of practice.</dd></div>
          </dl>
          <aside className="stats-explanation" aria-label="How these counts work">
            <h2>How these counts work</h2>
            <p>Daily review totals and streaks use UTC dates. Multiple reviews of the same card count separately.</p>
            <p>If you have not studied today, yesterday’s streak is kept. Missing a full day breaks the streak.</p>
          </aside>
        </>
      )}
    </section>
  )
}
