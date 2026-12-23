import api from './api'
import {
  COVENANT_CHAT_SITE,
  type ChatConversationModel,
  type ChatResumeModel,
  type ChatStreamEvent,
  type SendChatMessageModel,
  type StartChatModel,
} from './types/chat.types'

const EVENT_SEPARATOR = '\n\n'
const DATA_PREFIX = 'data:'
const EVENT_TYPES = ['delta', 'done', 'error']

export class ChatRequestError extends Error {
  readonly status: number

  constructor(status: number) {
    super(`Chat request failed with status ${status}`)
    this.name = 'ChatRequestError'
    this.status = status
  }
}

function isChatStreamEvent(value: unknown): value is ChatStreamEvent {
  if (typeof value !== 'object' || value === null) return false
  if (!('type' in value) || typeof value.type !== 'string') return false
  return EVENT_TYPES.includes(value.type)
}

function parseEvent(frame: string): ChatStreamEvent | null {
  const data = frame
    .split('\n')
    .filter((line) => line.startsWith(DATA_PREFIX))
    .map((line) => line.slice(DATA_PREFIX.length).trim())
    .join('')
  if (!data) return null

  try {
    const parsed: unknown = JSON.parse(data)
    return isChatStreamEvent(parsed) ? parsed : null
  } catch {
    return null
  }
}

export const chatService = {
  async startConversation(captchaResponse: string): Promise<string> {
    const payload: StartChatModel = { site: COVENANT_CHAT_SITE, captchaResponse }
    const response = await api.post<ChatConversationModel>('/api/chat', payload)
    return response.data.id
  },

  async uploadResume(conversationId: string, file: File): Promise<ChatResumeModel> {
    const form = new FormData()
    form.append('file', file)
    const response = await api.post<ChatResumeModel>(`/api/chat/${conversationId}/resume`, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })
    return response.data
  },

  async sendMessage(
    conversationId: string,
    message: string,
    onEvent: (event: ChatStreamEvent) => void,
  ): Promise<void> {
    const payload: SendChatMessageModel = { message }
    const response = await fetch(new URL(`api/chat/${conversationId}/messages`, api.defaults.baseURL), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Accept: 'text/event-stream' },
      body: JSON.stringify(payload),
    })
    if (!response.ok || !response.body) throw new ChatRequestError(response.status)

    const reader = response.body.getReader()
    const decoder = new TextDecoder()
    let buffer = ''
    for (;;) {
      const { done, value } = await reader.read()
      if (done) break
      buffer += decoder.decode(value, { stream: true })
      const frames = buffer.split(EVENT_SEPARATOR)
      buffer = frames.pop() ?? ''
      for (const frame of frames) {
        const event = parseEvent(frame)
        if (event) onEvent(event)
      }
    }
  },
}
