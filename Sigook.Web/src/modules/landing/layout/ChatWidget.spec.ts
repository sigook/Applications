import { describe, expect, it, vi } from 'vitest';
import { flushPromises, type VueWrapper } from '@vue/test-utils';
import { mountWithPlugins } from '@/testing/mountWithPlugins';
import { sendChatMessage, startChat, uploadChatResume } from '@/modules/landing/api';
import { CHAT_START_FAILED } from '@/modules/landing/composables/useChat';
import ChatWidget from '@/modules/landing/layout/ChatWidget.vue';

vi.mock('@/modules/landing/api', () => ({ startChat: vi.fn(), sendChatMessage: vi.fn(), uploadChatResume: vi.fn() }));
vi.mock('vue3-recaptcha2', async () => {
  const { defineComponent } = await import('vue');
  return {
    default: defineComponent({
      name: 'Vue3Recaptcha2',
      props: { sitekey: { type: String, default: '' } },
      emits: ['verify'],
      template: '<div class="recaptcha-stub" />',
    }),
  }
});

async function openWidget() {
  const wrapper = mountWithPlugins(ChatWidget);
  await wrapper.get('.chat-widget__launcher').trigger('click');
  return wrapper;
}

async function verifyCaptcha(wrapper: VueWrapper) {
  wrapper.findComponent({ name: 'Vue3Recaptcha2' }).vm.$emit('verify', 'token');
  await flushPromises();
}

async function startedWidget() {
  vi.mocked(startChat).mockResolvedValue('abc');
  const wrapper = await openWidget();
  await verifyCaptcha(wrapper);
  return wrapper;
}

function chooseFile(wrapper: VueWrapper, file: File | null) {
  const input = wrapper.get<HTMLInputElement>('.chat-widget__file');
  Object.defineProperty(input.element, 'files', { value: file ? [file] : [], configurable: true });
  return input.trigger('change');
}

describe('ChatWidget resume', () => {
  it('opens the file picker from the attach button', async () => {
    const wrapper = await startedWidget();
    const click = vi.spyOn(wrapper.get<HTMLInputElement>('.chat-widget__file').element, 'click');

    await wrapper.get('.chat-widget__attach').trigger('click');

    expect(click).toHaveBeenCalled();
  });

  it('uploads the chosen file and shows its name', async () => {
    const upload = vi.mocked(uploadChatResume)
      .mockResolvedValue({ fileName: 'cv.pdf', detailsRead: true })
    vi.mocked(sendChatMessage).mockResolvedValue();
    const wrapper = await startedWidget();
    const file = new File(['resume'], 'cv.pdf', { type: 'application/pdf' });

    await chooseFile(wrapper, file);
    await flushPromises();

    expect(upload).toHaveBeenCalledWith('abc', file);
    expect(wrapper.get('.chat-widget__resume').text()).toBe('Resume attached: cv.pdf');
  });

  it('does nothing when the picker is closed without a file', async () => {
    const upload = vi.mocked(uploadChatResume);
    const wrapper = await startedWidget();

    await chooseFile(wrapper, null);
    await flushPromises();

    expect(upload).not.toHaveBeenCalled();
    expect(wrapper.find('.chat-widget__resume').exists()).toBe(false);
  });
});

describe('ChatWidget', () => {
  it('shows only the launcher until it is opened', () => {
    const wrapper = mountWithPlugins(ChatWidget);

    expect(wrapper.find('.chat-widget__launcher').exists()).toBe(true);
    expect(wrapper.find('.chat-widget__panel').exists()).toBe(false);
  });

  it('asks for the captcha before allowing messages', async () => {
    const wrapper = await openWidget();

    expect(wrapper.findComponent({ name: 'Vue3Recaptcha2' }).exists()).toBe(true);
    expect(wrapper.find('.chat-widget__form').exists()).toBe(false);
    expect(wrapper.text()).toContain('This is an AI assistant');
  });

  it('starts the conversation with the captcha token and offers the quick replies', async () => {
    const startConversation = vi.mocked(startChat).mockResolvedValue('abc');
    const wrapper = await openWidget();

    await verifyCaptcha(wrapper);

    expect(startConversation).toHaveBeenCalledWith('token');
    expect(wrapper.find('.chat-widget__form').exists()).toBe(true);
    expect(wrapper.findAll('.chat-widget__quick-button').map((button) => button.text())).toEqual([
      'I need to hire staff',
      'I am looking for a job',
    ]);
  });

  it('shows the error and a fresh captcha when the conversation cannot start', async () => {
    vi.mocked(startChat).mockRejectedValue(new Error('boom'));
    const wrapper = await openWidget();

    await verifyCaptcha(wrapper);

    expect(wrapper.get('.chat-widget__error').text()).toBe(CHAT_START_FAILED);
    expect(wrapper.findComponent({ name: 'Vue3Recaptcha2' }).exists()).toBe(true);
    expect(wrapper.find('.chat-widget__form').exists()).toBe(false);
  });

  it('sends a quick reply and renders the streamed answer', async () => {
    const sendMessage = vi.mocked(sendChatMessage).mockImplementation(
      (_id, _message, onEvent) => {
        onEvent({ type: 'delta', text: 'Sure, which position?' });
        return Promise.resolve();
      },
    );
    const wrapper = await startedWidget();

    await wrapper.get('.chat-widget__quick-button').trigger('click');
    await flushPromises();

    expect(sendMessage).toHaveBeenCalledWith('abc', 'I need to hire staff', expect.any(Function));
    expect(wrapper.find('.chat-widget__quick').exists()).toBe(false);
    expect(wrapper.get('.chat-widget__bubble--user').text()).toBe('I need to hire staff');
    expect(wrapper.findAll('.chat-widget__bubble--assistant').at(-1)?.text()).toBe(
      'Sure, which position?',
    );
  });

  it('sends the typed message, clears the input and shows the typing indicator meanwhile', async () => {
    let finish: () => void = () => undefined;
    const sendMessage = vi.mocked(sendChatMessage).mockImplementation(
      () => new Promise<void>((resolve) => { finish = resolve }),
    );
    const wrapper = await startedWidget();
    const input = wrapper.get<HTMLInputElement>('.chat-widget__input');

    await input.setValue('We need 5 welders');
    await wrapper.get('.chat-widget__form').trigger('submit');
    await flushPromises();

    expect(sendMessage).toHaveBeenCalledWith('abc', 'We need 5 welders', expect.any(Function));
    expect(input.element.value).toBe('');
    expect(input.element.disabled).toBe(true);
    expect(wrapper.find('.chat-widget__typing').exists()).toBe(true);

    finish();
    await flushPromises();

    expect(wrapper.find('.chat-widget__typing').exists()).toBe(false);
    expect(input.element.disabled).toBe(false);
  });

  it('keeps the send button disabled while the input is empty', async () => {
    const wrapper = await startedWidget();

    expect(wrapper.get<HTMLButtonElement>('.chat-widget__send').element.disabled).toBe(true);
  });

  it('keeps the conversation when the panel is closed and reopened', async () => {
    const wrapper = await startedWidget();

    await wrapper.get('.chat-widget__close').trigger('click');
    expect(wrapper.find('.chat-widget__panel').exists()).toBe(false);

    await wrapper.get('.chat-widget__launcher').trigger('click');
    expect(wrapper.find('.chat-widget__form').exists()).toBe(true);
  });
});
