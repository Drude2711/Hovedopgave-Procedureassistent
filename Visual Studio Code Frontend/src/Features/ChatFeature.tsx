import * as React from "react";
import { GlobalContext } from "../Context/GlobalContext";
import { IChatMessage } from "../Api/Models/IChatMessage";
import { IChatTurn } from "../Api/Models/IChatTurn";

export interface IChatFeatureProps {
  title: string;
}

const newId = (): string => `${Date.now()}-${Math.random().toString(36).slice(2)}`;

export const ChatFeature: React.FunctionComponent<IChatFeatureProps> = (props: IChatFeatureProps) => {
  const [messages, setMessages] = React.useState<IChatMessage[]>([]);
  const [loading, setLoading] = React.useState<boolean>(false);
  const [input, setInput] = React.useState<string>("");
  const [viewAs, setViewAs] = React.useState<string>("admin");

  const globalContext = React.useContext(GlobalContext);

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

    try {
      const response = await globalContext.apiProvider.ask(question, history, viewAs);
      setMessages((prev) => [...prev, {
        id: newId(),
        role: "assistant",
        text: response.answer,
        sources: response.sources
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

  function onSend(): void {
    const question = input.trim();
    if (!question || loading) {
      return;
    }
    setInput("");
    void askQuestion(question);
  }

  return (
    <section>
      <h2>{props.title}</h2>

      {/* Demo-tilstand: skift mellem admin og medarbejder. Samtalen nulstilles, så tidligere svar ikke følger med */}
      <label>
        Se som:{" "}
        <select
          value={viewAs}
          onChange={(e) => { setViewAs(e.target.value); setMessages([]); }}
          disabled={loading}
        >
          <option value="admin">Admin</option>
          <option value="medarbejder">Medarbejder</option>
        </select>
      </label>

      {/* Beskederne */}
      <div>
        {messages.map((message) => (
          <div key={message.id}>
            <p>
              <strong>{message.role === "user" ? "Dig" : "Assistent"}:</strong> {message.text}
            </p>
            {message.sources && message.sources.length > 0 && (
              <p>
                <small>
                  {message.sources.length === 1 ? "Kilde:" : "Kilder:"}{" "}
                  {message.sources.map((source, index) => (
                    <React.Fragment key={source.title}>
                      {index > 0 && ", "}
                      <a href={source.url} target="_blank" rel="noreferrer">
                        {source.title}
                      </a>
                    </React.Fragment>
                  ))}
                </small>
              </p>
            )}
          </div>
        ))}
        {loading && <p>Søger i procedurerne…</p>}
      </div>

      {/* Input */}
      <input
        value={input}
        onChange={(e) => setInput(e.target.value)}
        placeholder="Skriv dit spørgsmål…"
        disabled={loading}
      />
      <button onClick={onSend} disabled={loading}>Send</button>
    </section>
  );
};