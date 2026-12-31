import { Component, type ErrorInfo, type ReactNode } from 'react'

type Props = { children: ReactNode; fallbackTitle?: string }
type State = { error: Error | null }

export class ErrorBoundary extends Component<Props, State> {
  state: State = { error: null }

  static getDerivedStateFromError(error: Error): State {
    return { error }
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('UI error', error, info.componentStack)
  }

  render() {
    if (this.state.error) {
      return (
        <div className="card forbidden-card" role="alert">
          <h1 className="page-title">{this.props.fallbackTitle || 'Помилка інтерфейсу'}</h1>
          <p className="page-sub">{this.state.error.message || 'Неочікувана помилка'}</p>
          <div className="toolbar" style={{ justifyContent: 'center' }}>
            <button
              className="btn btn-primary"
              type="button"
              onClick={() => {
                this.setState({ error: null })
                window.location.reload()
              }}
            >
              Перезавантажити
            </button>
            <button className="btn btn-ghost" type="button" onClick={() => (window.location.href = '/')}>
              На огляд
            </button>
          </div>
        </div>
      )
    }
    return this.props.children
  }
}
