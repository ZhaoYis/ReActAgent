export interface ChatRequest {
  input: string;
  sessionId?: string;
}

export interface ChatMessage {
  role: 'user' | 'assistant';
  content: string;
  sessionId?: string;
  state?: 'completed' | 'suspended';
  pendingQuestion?: string;
}

export interface ChatStreamPayload {
  text?: string;
  error?: string;
  content?: string;
  sessionId?: string;
  state?: 'completed' | 'suspended';
  pendingQuestion?: string;
}

export interface ChatStreamChunk {
  event?: string;
  data?: string;
}
