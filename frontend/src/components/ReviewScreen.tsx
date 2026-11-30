import { useEffect, useRef, useState, type KeyboardEvent } from 'react'
import { getDueCards, reviewCard, type Card, type ReviewQuality } from '../api/cards'
import type { Deck } from '../api/decks'

interface Props {
  deck: Deck
  onBack: () => void
}

const ratings: { label: string; hint: string; quality: ReviewQuality; shortcut: string }[] = [
  { label: 'Again', hint: 'Forgot', quality: 1, shortcut: '1' },
  { label: 'Hard', hint: 'Difficult', quality: 3, shortcut: '2' },
  { label: 'Good', hint: 'Remembered', quality: 4, shortcut: '3' },
  { label: 'Easy', hint: 'Effortless', quality: 5, shortcut: '4' },
]

export default function ReviewScreen({ deck, onBack }: Props) {
  const [cards, setCards] = useState<Card[]>([])
  const [flipped, setFlipped] = useState(false)
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState(false)
  const [saveError, setSaveError] = useState(false)
  const [saving, setSaving] = useState(false)
  const [reviewed, setReviewed] = useState(0)
  const [batch, setBatch] = useState(0)
  // ref 立即变化，防止 React 尚未重新渲染时快速点击或按键重复提交。
  const savingRef = useRef(false)
  const mountedRef = useRef(true)
  const titleRef = useRef<HTMLHeadingElement>(null)
  const card = cards[0]

  useEffect(() => {
    mountedRef.current = true
    return () => { mountedRef.current = false }
  }, [])

  useEffect(() => {
    const controller = new AbortController()
    getDueCards(deck.id, controller.signal)
      .then((result) => {
        if (controller.signal.aborted) return
        setCards(result)
        setFlipped(false)
        setSaveError(false)
      })
      .catch(() => {
        if (!controller.signal.aborted) setLoadError(true)
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [deck.id, batch])

  // 翻面或换卡后把焦点留在卡片内，键盘快捷键和屏幕阅读器都能跟上当前内容。
  useEffect(() => {
    if (!loading && !loadError) titleRef.current?.focus()
  }, [card?.id, flipped, loading, loadError])

  function loadNextBatch() {
    setLoading(true)
    setLoadError(false)
    setBatch((value) => value + 1)
  }

  async function submit(quality: ReviewQuality) {
    if (!card || !flipped || savingRef.current || loading || loadError || saveError) return
    savingRef.current = true
    setSaving(true)
    setSaveError(false)
    try {
      await reviewCard(card.id, quality)
      if (!mountedRef.current) return
      // 只有服务端确认成功才移走当前卡；算法和下次日期仍由后端决定。
      setCards((remaining) => remaining.slice(1))
      setFlipped(false)
      setReviewed((count) => count + 1)
      // 一批结束不代表当天完成，重新查询直到后端返回空列表。
      if (cards.length === 1) loadNextBatch()
    } catch {
      if (mountedRef.current) setSaveError(true)
    } finally {
      savingRef.current = false
      if (mountedRef.current) setSaving(false)
    }
  }

  function handleKeyDown(event: KeyboardEvent<HTMLElement>) {
    if (event.repeat || event.ctrlKey || event.metaKey || event.altKey) return
    const target = event.target
    if (target instanceof HTMLElement && (target.isContentEditable || target.matches('input, textarea, select'))) return
    const rating = ratings.find((item) => item.shortcut === event.key)
    if (rating && flipped && !saving && !loading && !saveError) {
      event.preventDefault()
      void submit(rating.quality)
    }
  }

  return (
    <section className="review-screen" aria-labelledby="review-title" onKeyDown={handleKeyDown}>
      <div className="review-toolbar">
        <button className="back-button" disabled={saving} onClick={() => { if (!savingRef.current) onBack() }}>← Back to decks</button>
        <span className="review-count" role="status">{reviewed} reviewed this session</span>
      </div>
      <div className="review-heading">
        <p className="eyebrow">TODAY’S PRACTICE</p>
        <h1 id="review-title" lang="en">{deck.name}</h1>
        <p>Recall the meaning, then reveal the answer.</p>
      </div>

      {loading ? (
        <div className="message-panel" role="status">Loading due cards…</div>
      ) : loadError ? (
        <div className="message-panel" role="alert">
          <h2>Unable to load cards</h2><p>Please check your connection and try again.</p>
          <button className="retry-button" onClick={loadNextBatch}>Try again</button>
        </div>
      ) : !card ? (
        <div className="message-panel review-complete" role="status">
          <span className="complete-mark" aria-hidden="true">✓</span>
          <h2>All caught up</h2><p>There are no cards due in this deck right now. Come back later to keep practicing.</p>
          <button className="retry-button" onClick={onBack}>Back to decks</button>
          <button className="text-button" onClick={loadNextBatch}>Check again</button>
        </div>
      ) : (
        <>
          <article className="study-card" aria-labelledby="current-word" aria-busy={saving}>
            <div className="study-card-top"><span className="card-label">{flipped ? 'ANSWER' : 'RECALL'}</span><span>{cards.length} left in this batch</span></div>
            <h2 id="current-word" className="study-word" lang="da" tabIndex={-1} ref={titleRef}>{card.infinitive}</h2>
            {!flipped ? (
              <div className="card-front">
                <p>Can you remember its meaning and forms?</p>
                <button className="retry-button" onClick={() => setFlipped(true)} aria-expanded={false}>Reveal answer</button>
              </div>
            ) : (
              <div className="card-answer">
                {card.pronunciation && <p className="pronunciation" lang="da">{card.pronunciation}</p>}
                <div className="word-meanings"><p lang="zh-CN">{card.meaningZh}</p><p lang="en">{card.meaningEn}</p></div>
                <dl className="word-forms">
                  <div><dt>Present</dt><dd lang="da">{card.present}</dd></div>
                  <div><dt>Past</dt><dd lang="da">{card.past}</dd></div>
                  <div><dt>Past participle</dt><dd lang="da">{card.pastParticiple}</dd></div>
                </dl>
                {card.example && <div className="learning-note"><h3>Example</h3><p lang="da">{card.example}</p>{card.exampleZh && <p className="example-translation" lang="zh-CN">{card.exampleZh}</p>}</div>}
                {card.usage && <div className="learning-note"><h3>Common usage</h3><p lang="zh-CN">{card.usage}</p></div>}
              </div>
            )}
          </article>
          {flipped && (
            <div className="rating-panel">
              <p id="rating-prompt">How well did you remember?<span>Or press 1–4</span></p>
              <div className="rating-buttons" role="group" aria-labelledby="rating-prompt">
                {ratings.map((rating) => (
                  <button key={rating.quality} className={`rating-button rating-${rating.label.toLowerCase()}`} disabled={saving || saveError} onClick={() => void submit(rating.quality)} aria-keyshortcuts={rating.shortcut}>
                    <span>{rating.label}<kbd>{rating.shortcut}</kbd></span><small>{rating.hint}</small>
                  </button>
                ))}
              </div>
            </div>
          )}
          {saving && <p className="review-feedback" role="status">Saving your review…</p>}
          {saveError && (
            <div className="save-error" role="alert">
              <p>We could not confirm your review was saved. Reload due cards before continuing to avoid submitting the same review twice.</p>
              <button className="retry-button" onClick={loadNextBatch}>Reload due cards</button>
            </div>
          )}
        </>
      )}
    </section>
  )
}
