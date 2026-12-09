import { IChatTurn } from "./IChatTurn";

export interface IAskRequest {
  question: string;
  history: IChatTurn[];
  viewAs?: string; // Demo-tilstand: "admin" eller "medarbejder"
}
