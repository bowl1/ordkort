import { useEffect, useState } from 'react'
import { getDecks, type Deck } from './api/decks'
import ReviewScreen from './components/ReviewScreen'
import './App.css'

export default function App() {
  // 页面只管理请求状态；词汇数据来自后端，不在前端重复保存固定词表。
  const [selectedDeck, setSelectedDeck] = useState<Deck | null>(null)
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
        // 页面卸载或请求被替换时的主动取消，不显示成加载失败。
        if (!controller.signal.aborted) setError(true)
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    // 避免旧请求在组件卸载后更新状态，也兼容 StrictMode 的开发检查。
    return () => controller.abort()
  }, [reload])

  function retry() {
    setLoading(true)
    setError(false)
    setReload((value) => value + 1)
  }

  // 返回列表时重新查询后端，让待复习数量反映刚保存的排程。
  function returnToDecks() {
    setSelectedDeck(null)
    retry()
  }

  const dueCount = decks.reduce((total, deck) => total + deck.dueCount, 0)

  return (
    <div className="app-shell">
      <header className="site-header">
        <div className="brand" aria-label="Ordkort 丹麦语动词卡">
          <span className="brand-mark" aria-hidden="true">o.</span>
          <span>Ordkort<span className="brand-caption">丹麦语动词卡</span></span>
        </div>
        <span className="header-note">一点丹麦语，每天都进步。</span>
      </header>

      <main id="main-content">
        {selectedDeck ? (
          <ReviewScreen key={selectedDeck.id} deck={selectedDeck} onBack={returnToDecks} />
        ) : (
          <>
            <section className="intro" aria-labelledby="page-title">
              <div>
                <p className="eyebrow">DANSKE VERBER · 丹麦语动词</p>
                <h1 id="page-title">从一个动词，<br />到每一天的积累。</h1>
                <p className="intro-text">认识常用动词，在一次次复习中记得更牢。</p>
              </div>
              <aside className="daily-note" aria-label="学习提示">
                <span className="note-label">DAG FOR DAG</span>
                <p>不用一次记住所有。<br /><strong>今天学一点，明天再见。</strong></p>
                <span className="note-line" aria-hidden="true" />
                <span className="note-caption">小步学习，反复巩固。</span>
              </aside>
            </section>

            <section className="deck-section" aria-labelledby="decks-title" aria-busy={loading}>
              <div className="section-heading">
                <div>
                  <p className="eyebrow">DIN SAMLING</p>
                  <h2 id="decks-title">动词卡组</h2>
                </div>
                {!loading && !error && decks.length > 0 && (
                  <p className="collection-summary">{decks.length} 个卡组<span aria-hidden="true"> / </span><strong>{dueCount} 张待复习</strong></p>
                )}
              </div>

              {loading ? (
                <div className="message-panel" role="status"><span className="loading-dot" aria-hidden="true" />正在加载卡组…</div>
              ) : error ? (
                <div className="message-panel" role="alert">
                  <h3>暂时无法加载卡组</h3>
                  <p>请稍后重试。</p>
                  <button className="retry-button" onClick={retry}>重新加载</button>
                </div>
              ) : decks.length === 0 ? (
                <div className="message-panel" role="status"><h3>暂无卡组</h3><p>卡组准备好后会显示在这里。</p></div>
              ) : (
                <ul className="deck-grid">
                  {decks.map((deck, index) => (
                    <li key={deck.id}>
                      <article className="deck-card" aria-labelledby={`deck-${deck.id}`}>
                        <div className="card-topline"><span className="card-label">VERBER</span><span className="card-number" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span></div>
                        <h3 id={`deck-${deck.id}`} lang="en">{deck.name}</h3>
                        <p className="card-description">{deck.description || '常用丹麦语动词 · 按原词表顺序分组'}</p>
                        <div className="card-footer">
                          <span className={`due-badge ${deck.dueCount === 0 ? 'is-clear' : ''}`}>
                            <span className="badge-dot" aria-hidden="true" />
                            {deck.dueCount > 0 ? `${deck.dueCount} 张待复习` : '暂无到期词卡'}
                          </span>
                          <button className="start-review" onClick={() => setSelectedDeck(deck)} aria-label={`复习 ${deck.name}`}>{deck.dueCount > 0 ? '开始复习' : '查看复习'} <span aria-hidden="true">→</span></button>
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
      <footer className="site-footer"><span>Ordkort</span><span lang="da">Lidt hver dag.</span></footer>
    </div>
  )
}
