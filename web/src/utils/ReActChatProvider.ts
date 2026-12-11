import { AbstractChatProvider, XRequest } from '@ant-design/x-sdk';
import type { TransformMessage, XRequestOptions } from '@ant-design/x-sdk';
import type { ChatMessage, ChatRequest, ChatStreamChunk } from '../types/chat';
import { parseEventData } from '../utils/chat';

const CHAT_URL = import.meta.env.VITE_CHAT_URL || '/chat/stream';

export class ReActChatProvider extends AbstractChatProvider<ChatMessage, ChatRequest, ChatStreamChunk> {
  private sessionId?: string;

  constructor() {
    super({
      request: XRequest<ChatRequest, ChatStreamChunk, ChatMessage>(CHAT_URL, {
        manual: true,
        headers: { 'Content-Type': 'application/json' },
        callbacks: {
          onSuccess: () => undefined,
          onError: (error) => {
            window.dispatchEvent(new CustomEvent('chat-request-error', { detail: error }));
          },
        },
      }),
    });
  }

  resetSession(): void {
    this.sessionId = undefined;
  }

  transformParams(
    requestParams: Partial<ChatRequest>,
    _options: XRequestOptions<ChatRequest, ChatStreamChunk, ChatMessage>,
  ): ChatRequest {
    return {
      input: requestParams.input?.trim() || '',
      sessionId: requestParams.sessionId || this.sessionId,
    };
  }

  transformLocalMessage(requestParams: Partial<ChatRequest>): ChatMessage {
    return { role: 'user', content: requestParams.input || '' };
  }

  transformMessage(info: TransformMessage<ChatMessage, ChatStreamChunk>): ChatMessage {
    const { originMessage, chunk } = info;
    const current: ChatMessage = originMessage || { role: 'assistant', content: '' };

    if (chunk?.event === 'delta') {
      const payload = parseEventData(chunk);
      return { ...current, content: current.content + (payload?.text || '') };
    }

    if (chunk?.event === 'event') {
      const payload = parseEventData(chunk);
      if (payload?.error) throw new Error(payload.error);
      return current;
    }

    if (chunk?.event === 'done') {
      const payload = parseEventData(chunk);
      if (payload?.sessionId) this.sessionId = payload.sessionId;
      return {
        ...current,
        content: payload?.content ?? current.content,
        sessionId: payload?.sessionId,
        state: payload?.state,
        pendingQuestion: payload?.pendingQuestion,
      };
    }

    return current;
  }
}
