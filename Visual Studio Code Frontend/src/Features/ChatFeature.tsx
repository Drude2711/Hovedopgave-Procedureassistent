import * as React from "react";
import {
  ActionButton,
  Dropdown,
  Icon,
  IDropdownOption,
  PrimaryButton,
  Spinner,
  SpinnerSize,
  TextField
} from "@fluentui/react";
import { GlobalContext } from "../Context/GlobalContext";
import { IChatMessage } from "../Api/Models/IChatMessage";
import { IChatTurn } from "../Api/Models/IChatTurn";
import { ChatMessageItem } from "../Components/Chat/ChatMessageItem";
import { WelcomeView } from "../Components/Chat/WelcomeView";
import styles from "./ChatFeature.module.scss";

export interface IChatFeatureProps {
  title: string;
}

const newId = (): string => `${Date.now()}-${Math.random().toString(36).slice(2)}`;

// Demo-tilstand: se assistenten som admin eller medarbejder
const viewAsOptions: IDropdownOption[] = [
  { key: "admin", text: "Admin" },
  { key: "medarbejder", text: "Medarbejder" }
];

// Forslag i den tomme chat
const suggestions: string[] = [
  "Hvor lang tids varsel skal jeg give for en feriedag?",
  "Hvordan melder jeg mig syg?",
  "Hvor lang skal min adgangskode være?"
];

export const ChatFeature: React.FunctionComponent<IChatFeatureProps> = (props: IChatFeatureProps) => {
  const [messages, setMessages] = React.useState<IChatMessage[]>([]);
  const [loading, setLoading] = React.useState<boolean>(false);
  const [input, setInput] = React.useState<string>("");
  const [viewAs, setViewAs] = React.useState<string>("admin");

  const globalContext = React.useContext(GlobalContext);
  const bottomRef = React.useRef<HTMLDivElement>(null);

  // Scroller ned til nyeste besked
  React.useEffect(() => {
    bottomRef.current?.scrollIntoView({ behavior: "smooth", block: "end" });
  }, [messages, loading]);

  // Sender spørgsmålet til backend
  async function askQuestion(question: string): Promise<void> {
    if (!globalContext) {
      return;
    }

    // Samtalen indtil nu sendes med, så modellen kan forstå opfølgende spørgsmål (fejlbeskeder springes over)
    const history: IChatTurn[] = messages
      .filter((m) => !m.isError)
      .map((m) => ({ role: m.role, text: m.text }));

    setMessages((prev) => [...prev, { id: newId(), role: "user", text: question }]);
    setLoading(true);

    // Måler tiden fra Send til svaret er modtaget
    const start = performance.now();
    try {
      const response = await globalContext.apiProvider.ask(question, history, viewAs);
      setMessages((prev) => [...prev, {
        id: newId(),
        role: "assistant",
        text: response.answer,
        sources: response.sources,
        durationSeconds: (performance.now() - start) / 1000
      }]);
    } catch (error) {
      console.error("Kunne ikke hente svar:", error);
      setMessages((prev) => [...prev, {
        id: newId(),
        role: "assistant",
        text: "Der opstod en fejl, og jeg kunne ikke hente et svar. Prøv igen senere.",
        isError: true
      }]);
    } finally {
      setLoading(false);
    }
  }

  // Send-knap og Enter
  function onSend(): void {
    const question = input.trim();
    if (!question || loading) {
      return;
    }
    setInput("");
    void askQuestion(question);
  }

  // Skift demo-tilstand. Samtalen nulstilles, så tidligere svar ikke følger med
  function onViewAsChange(_: React.FormEvent<HTMLDivElement>, option?: IDropdownOption): void {
    if (option) {
      setViewAs(option.key as string);
      setMessages([]);
    }
  }

  return (
    <section className={styles.chat}>
      {/* Header */}
      <header className={styles.header}>
        <div className={styles.brand}>
          <div className={styles.brandIcon}>
            <Icon iconName="Chat" aria-hidden="true" />
          </div>
          <div>
            <h2 className={styles.title}>{props.title}</h2>
            <span className={styles.subtitle}>Svar fra virksomhedens procedurer</span>
          </div>
        </div>
        <div className={styles.headerActions}>
          <Dropdown
            label="Se som"
            options={viewAsOptions}
            selectedKey={viewAs}
            onChange={onViewAsChange}
            disabled={loading}
            styles={{
              root: { display: "flex", alignItems: "center", gap: 8 },
              label: { fontSize: 12, fontWeight: 400, color: "#605e5c" },
              dropdown: { width: 150 }
            }}
          />
          <ActionButton
            iconProps={{ iconName: "Add" }}
            onClick={() => setMessages([])}
            disabled={loading || messages.length === 0}
          >
            Ny samtale
          </ActionButton>
        </div>
      </header>

      {/* Beskeder eller velkomst */}
      <div className={styles.messages} aria-live="polite">
        {messages.length === 0 && !loading ? (
          <WelcomeView suggestions={suggestions} onSuggestion={(q) => { void askQuestion(q); }} />
        ) : (
          <>
            {messages.map((message) => (
              <ChatMessageItem key={message.id} message={message} />
            ))}
            {loading && (
              <div className={styles.loading}>
                <Spinner size={SpinnerSize.small} label="Søger i procedurerne…" labelPosition="right" />
              </div>
            )}
          </>
        )}
        <div ref={bottomRef} />
      </div>

      {/* Inputfelt */}
      <footer className={styles.footer}>
        <TextField
          className={styles.input}
          ariaLabel="Dit spørgsmål"
          placeholder="Stil et spørgsmål om procedurerne…"
          value={input}
          onChange={(_, value) => setInput(value ?? "")}
          onKeyDown={(e) => {
            if (e.key === "Enter" && !e.shiftKey) {
              e.preventDefault();
              onSend();
            }
          }}
          disabled={loading}
          styles={{ fieldGroup: { height: 40 } }}
        />
        <PrimaryButton
          iconProps={{ iconName: "Send" }}
          ariaLabel="Send"
          onClick={onSend}
          disabled={loading || input.trim().length === 0}
          styles={{ root: { minWidth: 44, height: 40, padding: 0 } }}
        />
      </footer>
    </section>
  );
};
