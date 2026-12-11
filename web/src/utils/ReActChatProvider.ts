import { AbstractChatProvider, XRequest } from '@ant-design/x-sdk';
import type { TransformMessage, XRequestOptions } from '@ant-design/x-sdk';
import type { ChatMessage, ChatRequest, ChatStreamChunk, ChatStreamPayload } from '../types/chat';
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
      interactionId: requestParams.interactionId,
      decision: requestParams.decision,
    };
  }

  transformLocalMessage(requestParams: Partial<ChatRequest>): ChatMessage {
    const decisionText = requestParams.decision === 'approve'
      ? '已批准操作'
      : requestParams.decision === 'reject'
        ? '已拒绝操作'
        : requestParams.input || requestParams.decision;
    return {
      role: 'user',
      content: decisionText || requestParams.input || '',
      time: new Date().toISOString(),
      status: 'success',
    };
  }

  transformMessage(info: TransformMessage<ChatMessage, ChatStreamChunk>): ChatMessage {
    const { originMessage, chunk } = info;
    const current: ChatMessage = originMessage || {
      role: 'assistant',
      content: '',
      time: new Date().toISOString(),
      status: 'success',
    };

    if (chunk?.event === 'delta') {
      const payload = parseEventData(chunk);
      return { ...current, content: current.content + (payload?.text || '') };
    }

    if (chunk?.event === 'event') {
      const payload = parseEventData(chunk);
      if (!payload) return current;
      if (payload.error) {
        return { ...current, content: current.content || payload.error, status: 'error' };
      }
      return this.applyTraceEvent(current, payload);
    }

    if (chunk?.event === 'done') {
      const payload = parseEventData(chunk);
      if (payload?.sessionId) this.sessionId = payload.sessionId;
      return {
        ...current,
        content: payload?.content ?? current.content,
        time: new Date().toISOString(),
        status: 'success',
        sessionId: payload?.sessionId,
        state: payload?.state,
        pendingQuestion: payload?.pendingQuestion,
        pendingInteraction: payload?.pendingInteraction,
      };
    }

    return current;
  }

  private applyTraceEvent(message: ChatMessage, event: ChatStreamPayload): ChatMessage {
    if (event.type === 'ToolCall' && event.toolCallId) {
      const tool = {
        id: event.toolCallId,
        name: event.name || '未知工具',
        code: event.argumentsJson || '{}',
        status: 'running' as const,
        agentName: event.agentName,
      };
      const tools = [...(message.tools || [])];
      const index = tools.findIndex((item) => item.id === tool.id && item.agentName === tool.agentName);
      if (index < 0) tools.push(tool);
      else tools[index] = { ...tools[index], ...tool };
      return { ...message, tools, time: event.timestamp || message.time };
    }

    if (event.type === 'ToolResult' && event.toolCallId) {
      const tools = (message.tools || []).map((tool) => tool.id === event.toolCallId && tool.agentName === event.agentName
        ? {
            ...tool,
            status: event.isError ? 'error' as const : 'success' as const,
            output: event.observation,
            error: event.isError ? event.errorReason || event.observation || '工具执行失败。' : undefined,
          }
        : tool);
      return { ...message, tools, time: event.timestamp || message.time };
    }

    if (event.type === 'Error') {
      return {
        ...message,
        content: message.content || event.errorReason || '请求执行失败。',
        status: 'error',
        time: event.timestamp || message.time,
      };
    }

    return message;
  }
}
