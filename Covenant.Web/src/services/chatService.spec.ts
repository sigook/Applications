import { describe, expect, it, vi } from 'vitest'
import api from './api'
import { ChatRequestError, chatService } from './chatService'
import type { ChatStreamEvent } from './types/chat.types'

function streamResponse(chunks: string[], ok = true, status = 200) {
  const encoder = new TextEncoder()
  const pending = chunks.map((chunk) => encoder.encode(chunk))
  const read = () => {
    const value = pending.shift()
    return Promise.resolve(value ? { done: false, value } : { done: true, value: undefined })
  }
  return { ok, status, body: { getReader: () => ({ read }) } }
}

function stubFetch(response: unknown) {
  const fetchMock = vi.fn().mockResolvedValue(response)
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

async function collect(chunks: string[]) {
  stubFetch(streamResponse(chunks))
  const events: ChatStreamEvent[] = []
  await chatService.sendMessage('abc', 'Hello', (event) => events.push(event))
  return events
}

describe('chatService', () => {
  it('starts a conversation for the Covenant site and returns its id', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: { id: 'abc' } })

    const id = await chatService.startConversation('token')

    expect(post).toHaveBeenCalledWith('/api/chat', { site: 1, captchaResponse: 'token' })
    expect(id).toBe('abc')
  })

  it('uploads the resume as a form file and returns what the server read', async () => {
    const post = vi.spyOn(api, 'post').mockResolvedValue({ data: { fileName: 'cv.pdf', detailsRead: true } })
    const file = new File(['resume'], 'cv.pdf', { type: 'application/pdf' })

    const resume = await chatService.uploadResume('abc', file)

    const [url, form, config] = post.mock.calls[0] as [string, FormData, { headers: Record<string, string> }]
    expect(url).toBe('/api/chat/abc/resume')
    expect(config.headers['Content-Type']).toBe('multipart/form-data')
    expect(form.get('file')).toBe(file)
    expect(resume).toEqual({ fileName: 'cv.pdf', detailsRead: true })
  })

  it('posts the message to the conversation endpoint', async () => {
    const fetchMock = stubFetch(streamResponse([]))

    await chatService.sendMessage('abc', 'Hello', () => undefined)

    const [url, init] = fetchMock.mock.calls[0] as [URL, RequestInit]
    expect(url.toString()).toBe('http://localhost/api/chat/abc/messages')
    expect(init.method).toBe('POST')
    expect(init.body).toBe(JSON.stringify({ message: 'Hello' }))
  })

  it('emits every event of the stream in order', async () => {
    const events = await collect([
      'data: {"type":"delta","text":"Hi"}\n\ndata: {"type":"delta","text":" there"}\n\n',
      'data: {"type":"done","text":null}\n\n',
    ])

    expect(events).toEqual([
      { type: 'delta', text: 'Hi' },
      { type: 'delta', text: ' there' },
      { type: 'done', text: null },
    ])
  })

  it('joins an event that arrives split across chunks', async () => {
    const events = await collect(['data: {"type":"del', 'ta","text":"Hi"}\n', '\n'])

    expect(events).toEqual([{ type: 'delta', text: 'Hi' }])
  })

  it('ignores frames that are not valid chat events', async () => {
    const events = await collect([
      ': keep-alive\n\n',
      'data: not json\n\n',
      'data: {"type":"other"}\n\n',
      'data: 5\n\n',
      'data: {"text":"x"}\n\n',
      'data: {"type":"error","text":"Failed"}\n\n',
    ])

    expect(events).toEqual([{ type: 'error', text: 'Failed' }])
  })

  it('throws the response status when the request is rejected', async () => {
    stubFetch(streamResponse([], false, 429))

    const request = chatService.sendMessage('abc', 'Hello', () => undefined)

    await expect(request).rejects.toBeInstanceOf(ChatRequestError)
    await expect(request).rejects.toMatchObject({ status: 429 })
  })

  it('throws when the response has no body', async () => {
    stubFetch({ ok: true, status: 200, body: null })

    await expect(chatService.sendMessage('abc', 'Hello', () => undefined)).rejects.toBeInstanceOf(
      ChatRequestError,
    )
  })
})
