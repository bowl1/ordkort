import { useEffect, useState } from 'react'
import { getDecks, type Deck } from './api/decks'
import CardList from './components/CardList'
import ReviewScreen from './components/ReviewScreen'
import StatsScreen from './components/StatsScreen'
import './App.css'

// 用一个状态描述当前页面，只有词卡页和复习页需要携带选中的卡组。
type View = { page: 'decks' } | { page: 'stats' } | { page: 'cards' | 'review'; deck: Deck }

export default function App() {
  const [view, setView] = useState<View>({ page: 'decks' })
  const [decks, setDecks] = useState<Deck[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(false)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    getDecks(controller.signal)
      .then((result) => {
        if (!controller.signal.aborted) setDecks(result)
      })
      .catch(() => {
        if (!controller.signal.aborted) setError(true)
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [reload])

  function retry() {
    setLoading(true)
    setError(false)
    setReload((value) => value + 1)
  }

  // 返回列表时重新查询，待复习数量以刚保存的后端排程为准。
  function returnToDecks() {
    setView({ page: 'decks' })
    retry()
  }

  const dueCount = decks.reduce((total, deck) => total + deck.dueCount, 0)

  return (
    <div className="app-shell">
      <header className="site-header">
        <div className="brand" aria-label="Ordkort Danish verb cards">
          <span className="brand-mark" aria-hidden="true">o.</span>
          <span>Ordkort<span className="brand-caption">Danish verb cards</span></span>
        </div>
        {/* 复习期间只保留组件内受提交状态保护的返回按钮。 */}
        {view.page !== 'review' && (
          <nav className="app-nav" aria-label="Main navigation">
            <button onClick={returnToDecks} aria-current={view.page === 'decks' ? 'page' : undefined}>Decks</button>
            <button onClick={() => setView({ page: 'stats' })} aria-current={view.page === 'stats' ? 'page' : undefined}>Statistics</button>
          </nav>
        )}
      </header>

      <main id="main-content">
        {view.page === 'review' ? (
          <ReviewScreen key={view.deck.id} deck={view.deck} onBack={returnToDecks} />
        ) : view.page === 'cards' ? (
          <CardList key={view.deck.id} deck={view.deck} onBack={returnToDecks} />
        ) : view.page === 'stats' ? (
          <StatsScreen onBack={returnToDecks} />
        ) : (
          <>
            <section className="intro" aria-labelledby="page-title">
              <div>
                <p className="eyebrow">COMMON DANISH VERBS</p>
                <h1 id="page-title">One verb today.<br />A little more tomorrow.</h1>
                <p className="intro-text">Build your vocabulary, one thoughtful review at a time.</p>
              </div>
              <aside className="daily-note" aria-label="Study tip">
                <span className="note-label">DAY BY DAY</span>
                <p>You do not need to learn it all.<br /><strong>Learn a little. Come back tomorrow.</strong></p>
                <span className="note-line" aria-hidden="true" />
                <span className="note-caption">Small steps. Lasting memories.</span>
              </aside>
            </section>

            <section className="deck-section" aria-labelledby="decks-title" aria-busy={loading}>
              <div className="section-heading">
                <div><p className="eyebrow">YOUR COLLECTION</p><h2 id="decks-title">Verb decks</h2></div>
                {!loading && !error && decks.length > 0 && (
                  <p className="collection-summary">{decks.length} {decks.length === 1 ? 'deck' : 'decks'}<span aria-hidden="true"> / </span><strong>{dueCount} due now</strong></p>
                )}
              </div>
              {loading ? (
                <div className="message-panel" role="status"><span className="loading-dot" aria-hidden="true" />Loading decks…</div>
              ) : error ? (
                <div className="message-panel" role="alert">
                  <h3>Unable to load decks</h3><p>Please check your connection and try again.</p>
                  <button className="retry-button" onClick={retry}>Try again</button>
                </div>
              ) : decks.length === 0 ? (
                <div className="message-panel" role="status"><h3>No decks yet</h3><p>Your decks will appear here when they are ready.</p></div>
              ) : (
                <ul className="deck-grid">
                  {decks.map((deck, index) => (
                    <li key={deck.id}>
                      <article className="deck-card" aria-labelledby={`deck-${deck.id}`}>
                        <div className="card-topline"><span className="card-label">VERBS</span><span className="card-number" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span></div>
                        <h3 id={`deck-${deck.id}`}>{deck.name}</h3>
                        <p className="card-description">{deck.description || 'Common Danish verbs · grouped in source-list order'}</p>
                        <div className="card-footer">
                          <span className={`due-badge ${deck.dueCount === 0 ? 'is-clear' : ''}`}><span className="badge-dot" aria-hidden="true" />{deck.dueCount > 0 ? `${deck.dueCount} due now` : 'No cards due'}</span>
                          <div className="deck-actions">
                            <button className="text-button" onClick={() => setView({ page: 'cards', deck })} aria-label={`Browse cards in ${deck.name}`}>Browse cards</button>
                            <button className="start-review" onClick={() => setView({ page: 'review', deck })} aria-label={`Review ${deck.name}`}>{deck.dueCount > 0 ? 'Review' : 'Check due cards'} <span aria-hidden="true">→</span></button>
                          </div>
                        </div>
                      </article>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </>
        )}
      </main>
      <footer className="site-footer"><span>Ordkort</span><span>A little every day.</span></footer>
    </div>
  )
}
