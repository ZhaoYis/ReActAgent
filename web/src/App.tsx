import { useEffect, useState } from 'react';
import { Alert, Button, ConfigProvider, Layout, Space, Typography } from 'antd';
import { DeleteOutlined, MessageOutlined } from '@ant-design/icons';
import { XProvider } from '@ant-design/x';
import { useXChat } from '@ant-design/x-sdk';
import { ChatComposer } from './components/ChatComposer';
import { MessageList } from './components/MessageList';
import { ReActChatProvider } from './utils/ReActChatProvider';
import { getFriendlyError } from './utils/chat';
import type { PendingInteraction } from './types/chat';

const { Header, Content, Footer } = Layout;

export default function App() {
  const [provider] = useState(() => new ReActChatProvider());
  const [notice, setNotice] = useState<string>();
  const { messages, onRequest, isRequesting, abort, setMessages } = useXChat({
    provider,
    requestPlaceholder: { role: 'assistant', content: '', time: new Date().toISOString(), status: 'success' },
    requestFallback: {
      role: 'assistant',
      content: '这次回复没有完成，请重试。',
      time: new Date().toISOString(),
      status: 'error',
    },
  });

  useEffect(() => {
    const showError = (event: Event) => {
      setNotice(getFriendlyError((event as CustomEvent<unknown>).detail));
    };
    window.addEventListener('chat-request-error', showError);
    return () => window.removeEventListener('chat-request-error', showError);
  }, []);

  const newConversation = () => {
    abort();
    provider.resetSession();
    setMessages([]);
    setNotice(undefined);
  };

  return (
    <ConfigProvider theme={{ token: { colorPrimary: '#6558d3', borderRadius: 12, fontFamily: 'Inter, -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif' } }}>
      <XProvider>
        <Layout className="app-layout">
          <Header className="topbar">
            <div className="brand"><div className="brand-icon">✳</div><span>ReAct <b>Agent</b></span></div>
            <Space>
              <span className="online-status"><i />ReAct 助手</span>
              <Button icon={<DeleteOutlined />} onClick={newConversation}>新对话</Button>
            </Space>
          </Header>
          <Content className="chat-content">
            <div className="chat-heading">
              <div className="heading-icon"><MessageOutlined /></div>
              <div><Typography.Title level={4}>对话</Typography.Title><Typography.Text type="secondary">开始一次新的探索</Typography.Text></div>
            </div>
            {notice && <Alert className="error-alert" type="error" showIcon message={notice} closable onClose={() => setNotice(undefined)} />}
            <MessageList
              messages={messages}
              isRequesting={isRequesting}
              onDecision={(interaction: PendingInteraction, value: string) => {
                const selected = interaction.options.find((option) => option.value === value);
                const input = interaction.kind === 'Approval'
                  ? value === 'approve' ? '允许执行' : '拒绝执行'
                  : selected?.label || value;
                onRequest({ input, interactionId: interaction.id, decision: value });
              }}
            />
          </Content>
          <Footer className="chat-footer">
            <ChatComposer
              loading={isRequesting}
              onCancel={abort}
              onSubmit={(input) => {
                setNotice(undefined);
                onRequest({ input });
              }}
            />
          </Footer>
        </Layout>
      </XProvider>
    </ConfigProvider>
  );
}
