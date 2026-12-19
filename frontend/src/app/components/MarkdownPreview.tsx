import ReactMarkdown, { type Components } from 'react-markdown'
import remarkGfm from 'remark-gfm'
import scroll from '../../features/chats/components/ChatScrollbar.module.css'
import styles from './MarkdownPreview.module.css'

const components: Components = {
  a: ({ node: _, href, ...props }) => {
    if (!href) return <span>{props.children}</span>
    return href.startsWith('#') ? <a {...props} href={href} /> :
      <a {...props} href={href} target="_blank" rel="noopener noreferrer" />
  },
  img: ({ alt }) => alt ? <span>{alt}</span> : null,
  table: ({ children }) => (
    <div className={`${styles.horizontal} ${scroll.scrollbar}`} role="region" aria-label="Таблица" tabIndex={0}>
      <table>{children}</table>
    </div>
  ),
  pre: ({ children }) => (
    <pre className={`${styles.horizontal} ${scroll.scrollbar}`} aria-label="Блок кода" tabIndex={0}>{children}</pre>
  ),
}

const plainLinkComponents: Components = { ...components, a: ({ children }) => <span>{children}</span> }

export default function MarkdownPreview({ source, linked = true }: { source: string, linked?: boolean }) {
  return <div className={styles.markdown}>
    <ReactMarkdown remarkPlugins={[remarkGfm]} components={linked ? components : plainLinkComponents} skipHtml>{source}</ReactMarkdown>
  </div>
}
