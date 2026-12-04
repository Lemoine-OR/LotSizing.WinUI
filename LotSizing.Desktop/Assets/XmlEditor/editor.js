import { basicSetup } from "codemirror";
import { xml } from "@codemirror/lang-xml";
import { foldAll, foldedRanges, forceParsing, HighlightStyle, syntaxHighlighting, unfoldAll, unfoldEffect } from "@codemirror/language";
import { Compartment, EditorState, StateEffect, StateField } from "@codemirror/state";
import { Decoration, EditorView } from "@codemirror/view";
import { tags } from "@lezer/highlight";

const bridge = window.chrome?.webview;
const interaction = new Compartment();
const phrases = new Compartment();
const editorHost = document.querySelector("#editor");
let revision = null;
let readOnly = true;
let locale = "fr";

const frenchPhrases = {
  Find: "Rechercher",
  Replace: "Remplacer",
  next: "suivant",
  previous: "précédent",
  all: "tout",
  "match case": "respecter la casse",
  regexp: "expression régulière",
  "by word": "mot entier",
  replace: "remplacer",
  "replace all": "tout remplacer",
  close: "fermer",
  "Go to line": "Aller à la ligne",
  go: "aller",
  "replaced match on line $": "occurrence remplacée à la ligne $",
  "replaced $ matches": "$ occurrences remplacées",
  "current match": "occurrence actuelle",
  "on line": "à la ligne",
  "Fold line": "Replier la ligne",
  "Unfold line": "Déplier la ligne",
  "folded code": "code replié",
  unfold: "déplier",
  "Folded lines": "Lignes repliées",
  "Unfolded lines": "Lignes dépliées",
  to: "à",
  "Control character": "Caractère de contrôle",
  "Selection deleted": "Sélection supprimée",
  Completions: "Suggestions"
};

const localization = {
  fr: { title: "Éditeur XML", folding: "Repli du XML", fold: "Tout replier", unfold: "Tout déplier", editor: "XML de l’instance", phrases: frenchPhrases },
  en: { title: "XML editor", folding: "XML folding", fold: "Fold all", unfold: "Unfold all", editor: "Instance XML", phrases: {} },
  de: {
    title: "XML-Editor", folding: "XML ein- und ausklappen", fold: "Alles einklappen", unfold: "Alles ausklappen", editor: "XML der Instanz",
    phrases: {
      Find: "Suchen", Replace: "Ersetzen", next: "Weiter", previous: "Zurück", all: "Alle",
      "match case": "Groß-/Kleinschreibung beachten", regexp: "Regulärer Ausdruck", "by word": "Ganzes Wort",
      replace: "Ersetzen", "replace all": "Alle ersetzen", close: "Schließen", "Go to line": "Gehe zu Zeile", go: "Los",
      "replaced match on line $": "Treffer in Zeile $ ersetzt", "replaced $ matches": "$ Treffer ersetzt",
      "current match": "Aktueller Treffer", "on line": "in Zeile", "Fold line": "Zeile einklappen",
      "Unfold line": "Zeile ausklappen", "folded code": "eingeklappter Code", unfold: "Ausklappen",
      "Folded lines": "Eingeklappte Zeilen", "Unfolded lines": "Ausgeklappte Zeilen", to: "bis",
      "Control character": "Steuerzeichen", "Selection deleted": "Auswahl gelöscht", Completions: "Vorschläge"
    }
  },
  it: {
    title: "Editor XML", folding: "Compressione XML", fold: "Comprimi tutto", unfold: "Espandi tutto", editor: "XML dell’istanza",
    phrases: {
      Find: "Cerca", Replace: "Sostituisci", next: "Successivo", previous: "Precedente", all: "Tutti",
      "match case": "Distingui maiuscole e minuscole", regexp: "Espressione regolare", "by word": "Parola intera",
      replace: "Sostituisci", "replace all": "Sostituisci tutto", close: "Chiudi", "Go to line": "Vai alla riga", go: "Vai",
      "replaced match on line $": "Corrispondenza sostituita alla riga $", "replaced $ matches": "$ corrispondenze sostituite",
      "current match": "Corrispondenza corrente", "on line": "alla riga", "Fold line": "Comprimi riga",
      "Unfold line": "Espandi riga", "folded code": "codice compresso", unfold: "Espandi",
      "Folded lines": "Righe compresse", "Unfolded lines": "Righe espanse", to: "a",
      "Control character": "Carattere di controllo", "Selection deleted": "Selezione eliminata", Completions: "Suggerimenti"
    }
  }
};

function isSupportedLocale(value) {
  return typeof value === "string" && Object.hasOwn(localization, value);
}

function applyLocale() {
  const language = localization[locale];
  document.documentElement.lang = locale;
  document.title = language.title;
  document.querySelector(".toolbar").setAttribute("aria-label", language.folding);
  document.querySelector("#fold-all").textContent = language.fold;
  document.querySelector("#unfold-all").textContent = language.unfold;
}

function editorPhrases() {
  return EditorState.phrases.of(localization[locale].phrases);
}
const highlighting = HighlightStyle.define([
  { tag: [tags.tagName, tags.angleBracket, tags.processingInstruction], color: "var(--tag)" },
  { tag: tags.attributeName, color: "var(--attribute)" },
  { tag: [tags.attributeValue, tags.string, tags.character], color: "var(--value)" },
  { tag: tags.comment, color: "var(--comment)", fontStyle: "italic" },
  { tag: tags.invalid, color: "var(--invalid)", textDecoration: "underline" }
]);

const setDiagnostics = StateEffect.define();
const errorMark = Decoration.mark({ class: "xml-validation-error" });
const diagnostics = StateField.define({
  create: () => Decoration.none,
  update(previous, transaction) {
    const effect = transaction.effects.find(effect => effect.is(setDiagnostics));
    if (effect) return Decoration.set(effect.value, true);
    return transaction.docChanged ? Decoration.none : previous;
  },
  provide: field => EditorView.decorations.from(field)
});

const publishEdit = EditorView.updateListener.of(update => {
  if (update.docChanged && !readOnly && revision !== null) {
    bridge?.postMessage({ kind: "change", text: update.state.doc.toString(), revision });
  }
});

function interactionMode() {
  return [
    EditorState.readOnly.of(readOnly),
    EditorView.editable.of(!readOnly),
    EditorView.contentAttributes.of({
      "aria-label": localization[locale].editor,
      "aria-readonly": String(readOnly),
      ...(readOnly ? { tabindex: "0" } : {})
    })
  ];
}

function createState(text) {
  return EditorState.create({
    doc: text,
    extensions: [basicSetup, xml(), syntaxHighlighting(highlighting), interaction.of(interactionMode()), phrases.of(editorPhrases()), publishEdit, diagnostics]
  });
}

const view = new EditorView({ state: createState(""), parent: editorHost });

window.readXmlEditor = expectedRevision => expectedRevision === undefined || expectedRevision === revision
  ? view.state.doc.toString()
  : null;

bridge?.addEventListener("message", event => {
  const message = event.data;
  if (message?.kind === "language") {
    if (isSupportedLocale(message.locale) && locale !== message.locale) {
      locale = message.locale;
      applyLocale();
      view.dispatch({ effects: [interaction.reconfigure(interactionMode()), phrases.reconfigure(editorPhrases())] });
    }
    return;
  }
  if (message?.kind === "diagnostics" || message?.kind === "navigate") {
    if (message.revision !== revision ||
        (message.text !== null && message.text !== view.state.doc.toString())) return;

    if (message.kind === "diagnostics") {
      const ranges = message.ranges
        .filter(({ start, end }) => start >= 0 && start < end && end <= view.state.doc.length)
        .map(({ start, end }) => errorMark.range(start, end));
      view.dispatch({ effects: setDiagnostics.of(ranges) });
    } else {
      const { start, end } = message;
      if (start < 0 || start > end || end > view.state.doc.length) return;

      const effects = [];
      foldedRanges(view.state).between(start, end, (from, to) => {
        effects.push(unfoldEffect.of({ from, to }));
      });
      effects.push(EditorView.scrollIntoView(start, { y: "center", x: "center" }));
      view.dispatch({ effects, selection: { anchor: start, head: end } });
      view.focus();
    }
    return;
  }

  if (!message || typeof message.text !== "string" || typeof message.readOnly !== "boolean"
      || !Number.isSafeInteger(message.revision)) {
    return;
  }

  const needsModeChange = message.readOnly !== readOnly;
  const needsLocaleChange = isSupportedLocale(message.locale) && message.locale !== locale;
  if (needsLocaleChange) {
    locale = message.locale;
    applyLocale();
  }
  revision = message.revision;
  readOnly = message.readOnly;
  // CodeMirror normalizes document line breaks to LF.
  const text = message.text.replace(/\r\n?/g, "\n");
  if (text !== window.readXmlEditor()) {
    view.setState(createState(text));
  } else if (needsModeChange || needsLocaleChange) {
    view.dispatch({ effects: [interaction.reconfigure(interactionMode()), phrases.reconfigure(editorPhrases())] });
  }
});

document.querySelector("#fold-all").addEventListener("click", () => {
  forceParsing(view, view.state.doc.length, 200);
  foldAll(view);
});
document.querySelector("#unfold-all").addEventListener("click", () => unfoldAll(view));

bridge?.postMessage({ kind: "ready" });
