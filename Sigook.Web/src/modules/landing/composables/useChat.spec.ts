import { describe, expect, it, vi } from 'vitest';
import { ChatRequestError, sendChatMessage, startChat, uploadChatResume } from '@/modules/landing/api';
import type { ChatStreamEvent } from '@/modules/landing/types';
import {
  CHAT_RESUME_ATTACHED,
  CHAT_RESUME_FAILED,
  CHAT_START_FAILED,
  CHAT_TOO_MANY_REQUESTS,
  CHAT_UNAVAILABLE,
  useChat,
} from '@/modules/landing/composables/useChat';

vi.mock('@/app/security/apiService', () => ({ api: {} }));
vi.mock('@/modules/landing/api', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/modules/landing/api')>()),
  startChat: vi.fn(),
  sendChatMessage: vi.fn(),
  uploadChatResume: vi.fn(),
}));

function replyWith(events: ChatStreamEvent[]) {
  return vi.mocked(sendChatMessage).mockImplementation((_id, _message, onEvent) => {
    events.forEach(onEvent);
    return Promise.resolve();
  });
}

async function startedChat() {
  vi.mocked(startChat).mockResolvedValue('abc');
  const chat = useChat();
  await chat.start('token');
  return chat;
}

const resumeFile = () => new File(['resume'], 'cv.pdf', { type: 'application/pdf' });

function uploadRejectedWith(status: number) {
  return vi.mocked(uploadChatResume).mockRejectedValue({ status });
}

describe('useChat resume', () => {
  it('uploads the resume, remembers its name and tells the assistant', async () => {
    const upload = vi.mocked(uploadChatResume)
      .mockResolvedValue({ fileName: 'cv.pdf', detailsRead: true })
    const sendMessage = replyWith([{ type: 'delta', text: 'Got it' }]);
    const chat = await startedChat();
    const file = resumeFile();

    await chat.attachResume(file);

    expect(upload).toHaveBeenCalledWith('abc', file);
    expect(chat.resumeName.value).toBe('cv.pdf');
    expect(chat.isUploading.value).toBe(false);
    expect(sendMessage.mock.calls[0]?.[1]).toBe(CHAT_RESUME_ATTACHED);
    expect(chat.messages.value.map((message) => message.text)).toEqual([CHAT_RESUME_ATTACHED, 'Got it']);
  });

  it('reports a file that could not be attached without messaging the assistant', async () => {
    uploadRejectedWith(400);
    const sendMessage = replyWith([]);
    const chat = await startedChat();

    await chat.attachResume(resumeFile());

    expect(chat.error.value).toBe(CHAT_RESUME_FAILED);
    expect(chat.resumeName.value).toBeNull();
    expect(chat.isUploading.value).toBe(false);
    expect(sendMessage).not.toHaveBeenCalled();
  });

  it('reports too many uploads', async () => {
    uploadRejectedWith(429);
    const chat = await startedChat();

    await chat.attachResume(resumeFile());

    expect(chat.error.value).toBe(CHAT_TOO_MANY_REQUESTS);
  });

  it('does not upload before the chat starts', async () => {
    const upload = vi.mocked(uploadChatResume);
    const chat = useChat();

    await chat.attachResume(resumeFile());

    expect(upload).not.toHaveBeenCalled();
  });
});

describe('useChat', () => {
  it('stores the conversation id when the chat starts', async () => {
    const startConversation = vi.mocked(startChat).mockResolvedValue('abc');
    const { start, conversationId, isStarting, error } = useChat();

    const started = await start('token');

    expect(startConversation).toHaveBeenCalledWith('token');
    expect(started).toBe(true);
    expect(conversationId.value).toBe('abc');
    expect(isStarting.value).toBe(false);
    expect(error.value).toBeNull();
  });

  it('reports an error when the chat cannot start', async () => {
    vi.mocked(startChat).mockRejectedValue(new Error('boom'));
    const { start, conversationId, error } = useChat();

    const started = await start('token');

    expect(started).toBe(false);
    expect(conversationId.value).toBeNull();
    expect(error.value).toBe(CHAT_START_FAILED);
  });

  it('adds the visitor message and builds the reply from the deltas', async () => {
    const sendMessage = replyWith([
      { type: 'delta', text: 'Hi' },
      { type: 'delta', text: ' there' },
      { type: 'delta', text: null },
      { type: 'done', text: null },
    ]);
    const { send, messages, isSending } = await startedChat();

    await send('  Hello  ');

    expect(sendMessage).toHaveBeenCalledWith('abc', 'Hello', expect.any(Function));
    expect(messages.value.map((message) => [message.role, message.text])).toEqual([
      ['user', 'Hello'],
      ['assistant', 'Hi there'],
    ]);
    expect(isSending.value).toBe(false);
  });

  it('does not send before the chat starts', async () => {
    const sendMessage = replyWith([]);
    const { send, messages } = useChat();

    await send('Hello');

    expect(sendMessage).not.toHaveBeenCalled();
    expect(messages.value).toEqual([]);
  });

  it('does not send an empty message', async () => {
    const sendMessage = replyWith([]);
    const { send } = await startedChat();

    await send('   ');

    expect(sendMessage).not.toHaveBeenCalled();
  });

  it('ignores a second message while a reply is in progress', async () => {
    let finish: () => void = () => undefined;
    const sendMessage = vi.mocked(sendChatMessage).mockImplementation(
      () => new Promise<void>((resolve) => { finish = resolve }),
    );
    const { send, messages } = await startedChat();

    const first = send('One');
    await send('Two');
    finish();
    await first;

    expect(sendMessage).toHaveBeenCalledTimes(1);
    expect(messages.value.map((message) => message.text)).toEqual(['One']);
  });

  it('shows the error sent by the stream and drops the empty reply', async () => {
    replyWith([{ type: 'error', text: 'Something failed' }]);
    const { send, messages, error } = await startedChat();

    await send('Hello');

    expect(error.value).toBe('Something failed');
    expect(messages.value.map((message) => message.role)).toEqual(['user']);
  });

  it('falls back to the generic message when the stream error has no text', async () => {
    replyWith([{ type: 'error', text: null }]);
    const { send, error } = await startedChat();

    await send('Hello');

    expect(error.value).toBe(CHAT_UNAVAILABLE);
  });

  it('explains the rate limit when the request is throttled', async () => {
    vi.mocked(sendChatMessage).mockRejectedValue(new ChatRequestError(429));
    const { send, error, isSending } = await startedChat();

    await send('Hello');

    expect(error.value).toBe(CHAT_TOO_MANY_REQUESTS);
    expect(isSending.value).toBe(false);
  });

  it('reports the chat as unavailable on any other failure', async () => {
    vi.mocked(sendChatMessage).mockRejectedValue(new ChatRequestError(400));
    const { send, error } = await startedChat();

    await send('Hello');

    expect(error.value).toBe(CHAT_UNAVAILABLE);
  });
});
