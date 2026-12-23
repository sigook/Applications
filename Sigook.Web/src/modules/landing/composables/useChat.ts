import { reactive, ref } from 'vue';
import { sendChatMessage, startChat, uploadChatResume } from '@/modules/landing/api';
import type { ChatMessage, ChatStreamEvent } from '@/modules/landing/types';

export const CHAT_START_FAILED = 'We could not start the chat. Please try again.';
export const CHAT_UNAVAILABLE = 'The assistant is unavailable right now. Please use our contact form.';
export const CHAT_TOO_MANY_REQUESTS = 'Too many messages. Please wait a few minutes and try again.';
export const CHAT_RESUME_FAILED = 'We could not attach that file. Please use a PDF or Word file.';
export const CHAT_RESUME_ATTACHED = 'I attached my resume.';

const TOO_MANY_REQUESTS = 429;

function isTooManyRequests(caught: unknown): boolean {
  return typeof caught === 'object' && caught !== null && 'status' in caught && caught.status === TOO_MANY_REQUESTS;
}

export function useChat() {
  const messages = ref<ChatMessage[]>([]);
  const conversationId = ref<string | null>(null);
  const isStarting = ref(false);
  const isSending = ref(false);
  const isUploading = ref(false);
  const resumeName = ref<string | null>(null);
  const error = ref<string | null>(null);
  let nextId = 1;

  async function start(captchaResponse: string): Promise<boolean> {
    isStarting.value = true;
    error.value = null;
    try {
      conversationId.value = await startChat(captchaResponse);
      return true;
    } catch {
      error.value = CHAT_START_FAILED;
      return false;
    } finally {
      isStarting.value = false;
    }
  }

  async function send(text: string): Promise<void> {
    const message = text.trim();
    const id = conversationId.value;
    if (!message || !id || isSending.value) return;

    isSending.value = true;
    error.value = null;
    messages.value.push({ id: nextId++, role: 'user', text: message });
    const reply = reactive<ChatMessage>({ id: nextId++, role: 'assistant', text: '' });
    messages.value.push(reply);

    const onEvent = (event: ChatStreamEvent) => {
      if (event.type === 'delta') reply.text += event.text ?? '';
      if (event.type === 'error') error.value = event.text ?? CHAT_UNAVAILABLE;
    };

    try {
      await sendChatMessage(id, message, onEvent);
    } catch (caught: unknown) {
      error.value = isTooManyRequests(caught) ? CHAT_TOO_MANY_REQUESTS : CHAT_UNAVAILABLE;
    } finally {
      if (!reply.text) messages.value = messages.value.filter((item) => item.id !== reply.id);
      isSending.value = false;
    }
  }

  async function attachResume(file: File): Promise<void> {
    const id = conversationId.value;
    if (!id || isSending.value || isUploading.value) return;

    isUploading.value = true;
    error.value = null;
    try {
      const resume = await uploadChatResume(id, file);
      resumeName.value = resume.fileName;
    } catch (caught: unknown) {
      error.value = isTooManyRequests(caught) ? CHAT_TOO_MANY_REQUESTS : CHAT_RESUME_FAILED;
      return;
    } finally {
      isUploading.value = false;
    }
    await send(CHAT_RESUME_ATTACHED);
  }

  return {
    messages,
    conversationId,
    isStarting,
    isSending,
    isUploading,
    resumeName,
    error,
    start,
    send,
    attachResume,
  };
}
