import { api } from '@/app/security/apiService';
import { buildMultipartFormData } from '@/shared/utils/multipart';
import { generateFileName } from '@/shared/utils/fileNaming';
import type {
  JobSearchFilter,
  JobViewModel,
  ContactForm,
  CandidateFormData,
  CandidateApplyPayload,
  RegisteredApplyPayload,
  ChatConversationModel,
  ChatResumeModel,
  ChatStreamEvent,
  SendChatMessageModel,
  StartChatModel,
} from '@/modules/landing/types';

export const SIGOOK_CHAT_SITE = 2;

const CHAT_EVENT_SEPARATOR = '\n\n';
const CHAT_DATA_PREFIX = 'data:';
const CHAT_EVENT_TYPES = ['delta', 'done', 'error'];

export class ChatRequestError extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`Chat request failed with status ${status}`);
    this.name = 'ChatRequestError';
    this.status = status;
  }
}

function isChatStreamEvent(value: unknown): value is ChatStreamEvent {
  if (typeof value !== 'object' || value === null) return false;
  if (!('type' in value) || typeof value.type !== 'string') return false;
  return CHAT_EVENT_TYPES.includes(value.type);
}

function parseChatEvent(frame: string): ChatStreamEvent | null {
  const data = frame
    .split('\n')
    .filter((line) => line.startsWith(CHAT_DATA_PREFIX))
    .map((line) => line.slice(CHAT_DATA_PREFIX.length).trim())
    .join('');
  if (!data) return null;

  try {
    const parsed: unknown = JSON.parse(data);
    return isChatStreamEvent(parsed) ? parsed : null;
  } catch {
    return null;
  }
}

export async function startChat(captchaResponse: string): Promise<string> {
  const payload: StartChatModel = { site: SIGOOK_CHAT_SITE, captchaResponse };
  const conversation = await api.post<ChatConversationModel>('/api/chat', payload);
  return conversation.id;
}

export function uploadChatResume(conversationId: string, file: File): Promise<ChatResumeModel> {
  const form = new FormData();
  form.append('file', file);
  return api.post<ChatResumeModel>(`/api/chat/${conversationId}/resume`, form, {
    headers: { 'Content-Type': 'multipart/form-data' }
  });
}

export async function sendChatMessage(
  conversationId: string,
  message: string,
  onEvent: (event: ChatStreamEvent) => void,
): Promise<void> {
  const payload: SendChatMessageModel = { message };
  const response = await fetch(new URL(`api/chat/${conversationId}/messages`, import.meta.env.VUE_APP_URL_API), {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'text/event-stream' },
    body: JSON.stringify(payload),
  });
  if (!response.ok || !response.body) throw new ChatRequestError(response.status);

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true });
    const frames = buffer.split(CHAT_EVENT_SEPARATOR);
    buffer = frames.pop() ?? '';
    for (const frame of frames) {
      const event = parseChatEvent(frame);
      if (event) onEvent(event);
    }
  }
}

export function getJobs(filter: JobSearchFilter = {}): Promise<JobViewModel[]> {
  return api.get<JobViewModel[]>('/api/website/jobs', {
    params: { ...filter, countries: filter.countries ?? ['USA', 'CA'] }
  });
}

export function submitContactForm(contact: ContactForm): Promise<void> {
  return api.post('/api/website/contact', contact);
}

export function submitCandidate(formData: FormData): Promise<void> {
  return api.post('/api/website/candidate', formData, {
    headers: { 'Content-Type': 'multipart/form-data' }
  });
}

export function submitCandidateApplication(data: CandidateFormData, requestId?: string): Promise<void> {
  const fileName = data.resume ? generateFileName('Resume', data.resume.name) : null;

  const model: CandidateApplyPayload = {
    fullName: data.fullName,
    email: data.email,
    phone: data.phone,
    skills: data.skills,
    status: data.status || '',
    cityId: data.cityId,
    address: data.address,
    fileName,
    hasVehicle: data.hasVehicle,
    sourceId: data.sourceId || null,
    requestId,
  };

  return submitCandidate(buildMultipartFormData(model, fileName ? { [fileName]: data.resume } : {}));
}

export function submitRegisteredApplication(email: string, requestId: string): Promise<void> {
  const model: RegisteredApplyPayload = { email, requestId };
  return submitCandidate(buildMultipartFormData(model));
}
