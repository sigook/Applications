<template>
  <div class="chat-widget">
    <section
      v-if="isOpen"
      class="chat-widget__panel"
      role="dialog"
      aria-label="Sigook assistant"
    >
      <header class="chat-widget__header">
        <div>
          <p class="chat-widget__title">Sigook assistant</p>
          <p class="chat-widget__subtitle">Staffing help for companies and job seekers</p>
        </div>
        <button
          type="button"
          class="chat-widget__close"
          aria-label="Close chat"
          @click="isOpen = false"
        >
          &times;
        </button>
      </header>

      <div ref="log" class="chat-widget__log" aria-live="polite">
        <p class="chat-widget__bubble chat-widget__bubble--assistant">
          Hi! I can help you request staff for your company or find a job. How can I help you today?
        </p>

        <p
          v-for="message in messages"
          :key="message.id"
          class="chat-widget__bubble"
          :class="`chat-widget__bubble--${message.role}`"
        >
          <span v-if="message.text">{{ message.text }}</span>
          <span v-else class="chat-widget__typing" aria-label="Assistant is typing">
            <i></i><i></i><i></i>
          </span>
        </p>

        <div v-if="showQuickReplies" class="chat-widget__quick">
          <button
            v-for="reply in quickReplies"
            :key="reply"
            type="button"
            class="chat-widget__quick-button"
            @click="send(reply)"
          >
            {{ reply }}
          </button>
        </div>

        <p v-if="error" class="chat-widget__error" role="alert">{{ error }}</p>
      </div>

      <div v-if="!conversationId" class="chat-widget__gate">
        <p class="chat-widget__note">Please confirm you are human to start chatting.</p>
        <Vue3Recaptcha2
          v-if="!isStarting"
          :key="captchaKey"
          :sitekey="siteKey"
          @verify="handleVerified"
        />
        <p v-else class="chat-widget__note">Starting chat…</p>
      </div>

      <p v-if="resumeName" class="chat-widget__resume">Resume attached: {{ resumeName }}</p>

      <form v-if="conversationId" class="chat-widget__form" @submit.prevent="submit">
        <input
          ref="fileInput"
          class="chat-widget__file"
          type="file"
          :accept="RESUME_FORMATS"
          aria-label="Resume file"
          @change="handleFile"
        />
        <button
          type="button"
          class="chat-widget__attach"
          aria-label="Attach resume"
          title="Attach your resume (PDF or Word)"
          :disabled="isSending || isUploading"
          @click="fileInput?.click()"
        >
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path
              d="M16.5 6.5v10a4.5 4.5 0 0 1-9 0V5.8a3 3 0 0 1 6 0v9.7a1.5 1.5 0 0 1-3 0V7"
              fill="none"
              stroke="currentColor"
              stroke-width="1.8"
              stroke-linecap="round"
            />
          </svg>
        </button>
        <input
          v-model="draft"
          class="chat-widget__input"
          type="text"
          placeholder="Type your message"
          aria-label="Message"
          :maxlength="MAX_MESSAGE_LENGTH"
          :disabled="isSending || isUploading"
        />
        <button
          type="submit"
          class="chat-widget__send"
          :disabled="isSending || isUploading || !draft.trim()"
        >
          Send
        </button>
      </form>

      <p class="chat-widget__consent">
        This is an AI assistant. Messages are stored for up to 90 days to follow up on your request. Do not share
        sensitive data such as your SIN, SSN or banking details.
      </p>
    </section>

    <button
      v-else
      type="button"
      class="chat-widget__launcher"
      aria-label="Open chat"
      title="Chat with us"
      @click="isOpen = true"
    >
      <svg class="chat-widget__launcher-icon" viewBox="0 0 24 24" aria-hidden="true">
        <path
          d="M12 3C6.9 3 3 6.5 3 11c0 2.2 1 4.2 2.6 5.6L5 21l4.3-2.2c.9.2 1.8.4 2.7.4 5.1 0 9-3.5 9-8s-3.9-8-9-8Z"
        />
        <circle cx="8" cy="11" r="1.2" />
        <circle cx="12" cy="11" r="1.2" />
        <circle cx="16" cy="11" r="1.2" />
      </svg>
    </button>
  </div>
</template>

<script setup lang="ts">
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue';
import Vue3Recaptcha2 from 'vue3-recaptcha2';
import { useChat } from '@/modules/landing/composables/useChat';

const MAX_MESSAGE_LENGTH = 2000;
const RESUME_FORMATS = '.pdf,.doc,.docx';
const quickReplies = ['I need to hire staff', 'I am looking for a job'];

const siteKey = import.meta.env.VUE_APP_RE_CAPTCHA_SITE_KEY;
const {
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
} = useChat();

const isOpen = ref(false);
const draft = ref('');
const captchaKey = ref(0);
const log = useTemplateRef<HTMLDivElement>('log');
const fileInput = useTemplateRef<HTMLInputElement>('fileInput');

const showQuickReplies = computed(() => conversationId.value !== null && messages.value.length === 0);

async function handleVerified(token: string) {
  const started = await start(token);
  if (!started) captchaKey.value++;
}

async function handleFile() {
  const input = fileInput.value;
  const file = input?.files?.[0];
  if (!input || !file) return;
  input.value = '';
  await attachResume(file);
}

async function submit() {
  const text = draft.value;
  draft.value = '';
  await send(text);
}

watch(
  () => [messages.value.length, messages.value.at(-1)?.text, isOpen.value],
  async () => {
    await nextTick();
    if (log.value) log.value.scrollTop = log.value.scrollHeight;
  },
);
</script>

<style scoped>
.chat-widget {
  position: fixed;
  right: 20px;
  bottom: 20px;
  z-index: 940;
  font-family: var(--font-family, inherit);
}

.chat-widget * {
  box-sizing: border-box;
}

.chat-widget__launcher {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 58px;
  height: 58px;
  padding: 0;
  border: none;
  border-radius: 50%;
  background-color: var(--c-brand-cyan, #00adef);
  cursor: pointer;
  box-shadow: 0 10px 24px rgba(0, 0, 0, 0.25);
  transition: background-color 0.18s ease, transform 0.18s ease;
}

.chat-widget__launcher:hover {
  background-color: var(--c-brand-cyan-strong, #0098d6);
  transform: scale(1.06);
}

.chat-widget__launcher:focus-visible {
  outline: 3px solid var(--c-brand-navy, #0f2f44);
  outline-offset: 3px;
}

.chat-widget__launcher-icon {
  width: 30px;
  height: 30px;
}

.chat-widget__launcher-icon path {
  fill: var(--c-brand-navy, #0f2f44);
}

.chat-widget__launcher-icon circle {
  fill: var(--c-brand-cyan, #00adef);
}

.chat-widget__panel {
  display: flex;
  flex-direction: column;
  width: 360px;
  max-width: calc(100vw - 24px);
  height: 540px;
  max-height: calc(100vh - 40px);
  border-radius: 16px;
  background-color: #ffffff;
  box-shadow: 0 18px 40px rgba(0, 0, 0, 0.3);
  overflow: hidden;
}

.chat-widget__header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 14px 16px;
  background-color: var(--c-brand-navy, #0f2f44);
  color: #ffffff;
}

.chat-widget__title {
  margin: 0;
  font-weight: 700;
  font-size: 1rem;
}

.chat-widget__subtitle {
  margin: 0;
  font-size: 0.75rem;
  color: #d0d0d0;
}

.chat-widget__close {
  border: none;
  background: none;
  color: #ffffff;
  font-size: 1.6rem;
  line-height: 1;
  cursor: pointer;
}

.chat-widget__log {
  flex: 1;
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 14px;
  overflow-y: auto;
  background-color: #fafafa;
}

.chat-widget__bubble {
  max-width: 85%;
  margin: 0;
  padding: 9px 13px;
  border-radius: 14px;
  font-size: 0.9rem;
  line-height: 1.4;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.chat-widget__bubble--assistant {
  align-self: flex-start;
  background-color: #ececec;
  color: var(--c-brand-navy, #0f2f44);
}

.chat-widget__bubble--user {
  align-self: flex-end;
  background-color: var(--c-brand-navy, #0f2f44);
  color: #ffffff;
}

.chat-widget__typing {
  display: inline-flex;
  gap: 4px;
}

.chat-widget__typing i {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background-color: #777777;
  animation: chat-widget-blink 1.2s infinite ease-in-out;
}

.chat-widget__typing i:nth-child(2) {
  animation-delay: 0.2s;
}

.chat-widget__typing i:nth-child(3) {
  animation-delay: 0.4s;
}

@keyframes chat-widget-blink {
  0%,
  80%,
  100% {
    opacity: 0.25;
  }
  40% {
    opacity: 1;
  }
}

.chat-widget__quick {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.chat-widget__quick-button {
  padding: 7px 14px;
  border: 1px solid var(--c-brand-navy, #0f2f44);
  border-radius: 999px;
  background-color: #ffffff;
  color: var(--c-brand-navy, #0f2f44);
  font-size: 0.85rem;
  font-weight: 600;
  cursor: pointer;
}

.chat-widget__quick-button:hover {
  background-color: #eaf6fc;
}

.chat-widget__error {
  margin: 0;
  color: #c0392b;
  font-size: 0.85rem;
}

.chat-widget__gate {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  padding: 12px;
  border-top: 1px solid #ececec;
}

.chat-widget__note {
  margin: 0;
  font-size: 0.85rem;
  color: #555555;
  text-align: center;
}

.chat-widget__form {
  display: flex;
  gap: 8px;
  padding: 10px 12px;
  border-top: 1px solid #ececec;
}

.chat-widget__file {
  display: none;
}

.chat-widget__attach {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 36px;
  height: 36px;
  padding: 0;
  border: 1px solid #dcdcdc;
  border-radius: 50%;
  background-color: #ffffff;
  color: var(--c-brand-navy, #0f2f44);
  cursor: pointer;
}

.chat-widget__attach svg {
  width: 20px;
  height: 20px;
}

.chat-widget__attach:disabled {
  opacity: 0.5;
  cursor: not-allowed;
}

.chat-widget__attach:focus-visible {
  outline: 2px solid var(--c-brand-cyan, #00adef);
  outline-offset: 2px;
}

.chat-widget__resume {
  margin: 0;
  padding: 6px 14px;
  border-top: 1px solid #ececec;
  font-size: 0.75rem;
  color: var(--c-brand-navy, #0f2f44);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.chat-widget__input {
  flex: 1;
  min-width: 0;
  padding: 9px 14px;
  border: 1px solid #dcdcdc;
  border-radius: 999px;
  font-size: 0.9rem;
  outline: none;
  color: var(--c-brand-navy, #0f2f44);
  background-color: #ffffff;
}

.chat-widget__input:focus {
  border-color: var(--c-brand-cyan, #00adef);
  box-shadow: 0 0 0 2px rgba(0, 173, 239, 0.2);
}

.chat-widget__send {
  padding: 9px 16px;
  border: none;
  border-radius: 999px;
  background-color: var(--c-brand-navy, #0f2f44);
  color: #ffffff;
  font-weight: 700;
  font-size: 0.85rem;
  cursor: pointer;
}

.chat-widget__send:disabled {
  opacity: 0.5;
  cursor: not-allowed;
}

.chat-widget__consent {
  margin: 0;
  padding: 0 12px 10px;
  font-size: 0.7rem;
  line-height: 1.3;
  color: #777777;
  text-align: center;
}

@media (max-width: 480px) {
  .chat-widget {
    right: 12px;
    bottom: 12px;
  }

  .chat-widget__panel {
    width: calc(100vw - 24px);
    height: calc(100vh - 24px);
    max-height: 600px;
  }
}

@media (prefers-reduced-motion: reduce) {
  .chat-widget__launcher {
    transition: none;
  }

  .chat-widget__launcher:hover {
    transform: none;
  }

  .chat-widget__typing i {
    animation: none;
  }
}
</style>
