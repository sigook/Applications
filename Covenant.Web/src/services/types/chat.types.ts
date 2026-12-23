export const COVENANT_CHAT_SITE = 1

export interface StartChatModel {
  site: number
  captchaResponse: string
}

export interface ChatConversationModel {
  id: string
}

export interface SendChatMessageModel {
  message: string
}

export interface ChatResumeModel {
  fileName: string
  detailsRead: boolean
}

export type ChatStreamEventType = 'delta' | 'done' | 'error'

export interface ChatStreamEvent {
  type: ChatStreamEventType
  text: string | null
}

export type ChatMessageRole = 'user' | 'assistant'

export interface ChatMessage {
  id: number
  role: ChatMessageRole
  text: string
}
