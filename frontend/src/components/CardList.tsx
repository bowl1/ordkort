import { useEffect, useState, type FormEvent } from 'react'
import { getCards, type Card } from '../api/cards'
import type { Deck } from '../api/decks'

interface Props {
  deck: Deck
  onBack: () => void
}

export default function CardList({ deck, onBack }: Props) {
  const [cards, setCards] = useState<Card[]>([])
  // 输入内容与已提交查询分开，避免每输入一个字符就发请求。
  const [input, setInput] = useState('')
  const [query, setQuery] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(false)
  const [reload, setReload] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    getCards(deck.id, query, controller.signal)
      .then((result) => {
        if (!controller.signal.aborted) setCards(result)
      })
      .catch(() => {
        if (!controller.signal.aborted) setError(true)
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    // 搜索变化或离开页面时取消旧请求，旧结果不会覆盖新搜索。
    return () => controller.abort()
  }, [deck.id, query, reload])

  function load(search: string) {
    setQuery(search.trim())
    setLoading(true)
    setError(false)
    setReload((value) => value + 1)
  }

  function handleSearch(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    load(input)
  }

  return (
    <section className="browse-screen" aria-labelledby="cards-title">
      <button className="back-button" onClick={onBack}>← Back to decks</button>
      <div className="review-heading">
        <p className="eyebrow">BROWSE THE VOCABULARY</p>
        <h1 id="cards-title">{deck.name}</h1>
        <p>Explore the forms, meanings and everyday usage of each verb.</p>
      </div>
      <form className="search-form" role="search" onSubmit={handleSearch}>
        <label htmlFor="card-search">Search Danish verbs, English or Chinese meanings</label>
        <div className="search-controls">
          <input id="card-search" type="search" value={input} onChange={(event) => setInput(event.target.value)} placeholder="e.g. acceptere or accept" />
          <button className="primary-button" type="submit">Search</button>
          {(input || query) && <button className="text-button" type="button" onClick={() => { setInput(''); load('') }}>Clear</button>}
        </div>
      </form>

      {loading ? (
        <div className="message-panel" role="status">Loading cards…</div>
      ) : error ? (
        <div className="message-panel" role="alert">
          <h2>Unable to load cards</h2><p>Please check your connection and try again.</p>
          <button className="retry-button" onClick={() => load(query)}>Try again</button>
        </div>
      ) : cards.length === 0 ? (
        <div className="message-panel" role="status">
          <h2>{query ? 'No matching cards' : 'No cards in this deck'}</h2>
          <p>{query ? 'Try another verb or meaning, or clear your search.' : 'Cards will appear here when this deck is ready.'}</p>
        </div>
      ) : (
        <>
          <p className="results-count" role="status">{cards.length} {cards.length === 1 ? 'card' : 'cards'}{query && <> matching “{query}”</>}</p>
          <ul className="vocabulary-list">
            {cards.map((card) => (
              <li key={card.id}>
                <article className="vocabulary-card" aria-labelledby={`word-${card.id}`}>
                  <h2 id={`word-${card.id}`} lang="da">{card.infinitive}</h2>
                  {card.pronunciation && <p className="list-pronunciation" lang="da">{card.pronunciation}</p>}
                  <p className="list-meaning" lang="en">{card.meaningEn}</p>
                  <p className="list-translation" lang="zh-CN">{card.meaningZh}</p>
                  <dl className="word-forms">
                    <div><dt>Present</dt><dd lang="da">{card.present}</dd></div>
                    <div><dt>Past</dt><dd lang="da">{card.past}</dd></div>
                    <div><dt>Past participle</dt><dd lang="da">{card.pastParticiple}</dd></div>
                  </dl>
                  {(card.example || card.usage) && (
                    // 原生 details 自带键盘交互，不需要额外状态或组件库。
                    <details className="card-details">
                      <summary>Example &amp; usage</summary>
                      {card.example && <div className="learning-note"><h3>Example</h3><p lang="da">{card.example}</p>{card.exampleZh && <p className="example-translation" lang="zh-CN">{card.exampleZh}</p>}</div>}
                      {card.usage && <div className="learning-note"><h3>Common usage</h3><p lang="zh-CN">{card.usage}</p></div>}
                    </details>
                  )}
                </article>
              </li>
            ))}
          </ul>
        </>
      )}
    </section>
  )
}
