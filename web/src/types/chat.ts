export interface ChatRequest {
  input: string;
  sessionId?: string;
}

export type MessageStatus = 'success' | 'error';
export type ToolStatus = 'running' | 'success' | 'error';

export interface ChatTool {
  id: string;
  name: string;
  code: string;
  status: ToolStatus;
  output?: unknown;
  error?: string;
  agentName?: string;
}

export interface ChatMessage {
  role: 'user' | 'assistant';
  content: string;
  time: string;
  status: MessageStatus;
  tools?: ChatTool[];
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
  type?: string;
  timestamp?: string;
  agentName?: string;
  name?: string;
  toolCallId?: string;
  argumentsJson?: string;
  observation?: string;
  isError?: boolean;
  errorReason?: string;
}

export interface ChatStreamChunk {
  event?: string;
  data?: string;
}
