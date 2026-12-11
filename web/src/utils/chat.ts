import type { ChatStreamChunk, ChatStreamPayload } from '../types/chat';

export function parseEventData(chunk?: ChatStreamChunk): ChatStreamPayload | null {
  if (!chunk?.data || chunk.data === '[DONE]') return null;

  try {
    return JSON.parse(chunk.data) as ChatStreamPayload;
  } catch {
    throw new Error('服务器返回了无法识别的数据，请稍后重试。');
  }
}

export function getFriendlyError(error: unknown): string {
  if (error instanceof Error) {
    if (error.name === 'AbortError') return '回复已停止。';
    if (error.message.includes('Failed to fetch')) {
      return '无法连接到对话服务，请确认后端已在 localhost:5000 启动。';
    }
    return error.message || '请求失败，请稍后重试。';
  }
  return '发生未知错误，请稍后重试。';
}
