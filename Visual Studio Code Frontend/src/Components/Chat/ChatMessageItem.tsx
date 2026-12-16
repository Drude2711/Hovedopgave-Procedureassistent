import * as React from "react";
import { Icon, IconButton, MessageBar, MessageBarType, TooltipHost } from "@fluentui/react";
import { IChatMessage } from "../../Api/Models/IChatMessage";
import styles from "../../Features/ChatFeature.module.scss";

export interface IChatMessageItemProps {
  message: IChatMessage;
}

const NOT_FOUND_START = "Det ved jeg ikke";

// Én besked i chatten: brugerens spørgsmål eller assistentens svar
export const ChatMessageItem: React.FunctionComponent<IChatMessageItemProps> = (props: IChatMessageItemProps) => {
  const { message } = props;
  const [feedback, setFeedback] = React.useState<"up" | "down" | undefined>(undefined);
  const [copied, setCopied] = React.useState<boolean>(false);

  // Brugerens spørgsmål
  if (message.role === "user") {
    return (
      <div className={styles.userRow}>
        <div className={styles.userBubble}>{message.text}</div>
      </div>
    );
  }

  // Fejl fra backend
  if (message.isError) {
    return (
      <MessageBar messageBarType={MessageBarType.error} isMultiline>
        {message.text}
      </MessageBar>
    );
  }

  const sources = message.sources ?? [];
  const isNotFound = sources.length === 0 && message.text.startsWith(NOT_FOUND_START);

  // Svartid, fx "Svar på 11,2 s"
  const durationText = message.durationSeconds !== undefined
    ? `Svar på ${message.durationSeconds.toFixed(1).replace(".", ",")} s`
    : undefined;

  // Kopierer svaret til udklipsholderen
  async function copyAnswer(): Promise<void> {
    try {
      await navigator.clipboard.writeText(message.text);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } catch (error) {
      console.error("Kunne ikke kopiere svaret:", error);
    }
  }

  return (
    <div className={styles.assistantRow}>
      <div className={styles.avatar}>
        <Icon iconName="Robot" aria-hidden="true" />
      </div>

      {isNotFound ? (
        // "Det ved jeg ikke" vises i en grå boks, så det skiller sig ud fra et rigtigt svar
        <div className={styles.notFoundCard}>
          <Icon iconName="Info" className={styles.notFoundIcon} aria-hidden="true" />
          <div>
            <p className={styles.answerText}>{message.text}</p>
            <span className={styles.hint}>Prøv at formulere spørgsmålet anderledes.</span>
            {durationText && <span className={styles.hint}> · {durationText}</span>}
          </div>
        </div>
      ) : (
        <div className={styles.assistantCard}>
          <p className={styles.answerText}>{message.text}</p>

          {sources.length > 0 && (
            <div>
              <span className={styles.sourcesLabel}>{sources.length === 1 ? "Kilde" : "Kilder"}</span>
              <div className={styles.sources}>
                {sources.map((source) => (
                  <a
                    key={source.title}
                    className={styles.sourceChip}
                    href={source.url}
                    target="procedure-dokument"
                    rel="noreferrer"
                    data-interception="off"
                  >
                    <Icon iconName="WordDocument" className={styles.wordIcon} aria-hidden="true" />
                    {source.title}
                  </a>
                ))}
              </div>
            </div>
          )}

          {/* Feedback: gemmes kun i browseren indtil videre */}
          <div className={styles.feedback}>
            <span className={styles.feedbackLabel}>Var svaret nyttigt?</span>
            <IconButton
              iconProps={{ iconName: feedback === "up" ? "LikeSolid" : "Like" }}
              ariaLabel="Ja, svaret var nyttigt"
              title="Ja"
              onClick={() => setFeedback(feedback === "up" ? undefined : "up")}
            />
            <IconButton
              iconProps={{ iconName: feedback === "down" ? "DislikeSolid" : "Dislike" }}
              ariaLabel="Nej, svaret var ikke nyttigt"
              title="Nej"
              onClick={() => setFeedback(feedback === "down" ? undefined : "down")}
            />
            <TooltipHost content={copied ? "Kopieret" : "Kopiér svar"}>
              <IconButton
                iconProps={{ iconName: copied ? "CheckMark" : "Copy" }}
                ariaLabel="Kopiér svar"
                onClick={() => { void copyAnswer(); }}
              />
            </TooltipHost>
            {durationText && <span className={styles.duration}>{durationText}</span>}
          </div>
        </div>
      )}
    </div>
  );
};
