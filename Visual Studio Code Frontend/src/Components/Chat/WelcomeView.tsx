import * as React from "react";
import { Icon } from "@fluentui/react";
import styles from "../../Features/ChatFeature.module.scss";

export interface IWelcomeViewProps {
  suggestions: string[];
  onSuggestion: (question: string) => void;
}

// Tom chat med forslag til spørgsmål
export const WelcomeView: React.FunctionComponent<IWelcomeViewProps> = (props: IWelcomeViewProps) => {
  return (
    <div className={styles.welcome}>
      <div className={styles.welcomeIcon}>
        <Icon iconName="Robot" aria-hidden="true" />
      </div>
      <div>
        <h3 className={styles.welcomeTitle}>Hvad kan jeg hjælpe med?</h3>
        <p className={styles.welcomeText}>
          Stil et spørgsmål om virksomhedens procedurer. Jeg svarer ud fra dokumenterne i SharePoint og viser altid, hvor svaret kommer fra.
        </p>
      </div>
      <div className={styles.suggestions}>
        <span className={styles.sourcesLabel}>Forslag</span>
        {props.suggestions.map((suggestion) => (
          <button
            key={suggestion}
            type="button"
            className={styles.suggestion}
            onClick={() => props.onSuggestion(suggestion)}
          >
            <Icon iconName="Chat" aria-hidden="true" />
            {suggestion}
          </button>
        ))}
      </div>
    </div>
  );
};
