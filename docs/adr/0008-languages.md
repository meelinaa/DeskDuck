# 8. Texts in five languages

**Status:** accepted

## Context

All texts were in German and part of the code and the XAML files. The app is now available in English, German, French, Spanish and Simplified Chinese.

WinUI has its own resource files (`.resw`). They only work in the WinUI project. But most texts for the user are created in Core, for example the explanations of problems. The compiler and the tests check that every problem has a text.

## Decision

- All texts are in `.resx` files in Core, with English as the neutral language. `Strings` offers a property or a method for each text. A wrong name or a missing value is therefore a compiler error, also in XAML with `x:Bind`.
- `AppLanguage` holds the language for the whole process. It does not use the culture of the current thread, because background services would keep the old language after a change.
- The default is the language of Windows. Languages that are not available use English. Traditional Chinese uses the simplified texts, because they help these users more than English.
- A new language applies immediately to notifications and to all windows that are opened after that. Windows that are already open keep their texts.
- The names of the built-in senders (`SystemMonitor`, `Weather`, `Reminder`, `Focus` and `DeskDuck`) are not translated. Otherwise, the rules for a sender would no longer apply after a change of the language. The titles are translated.
- The prompt for the language model is also translated. With a German prompt, `llama3.2` answered English questions in German. Earlier versions copied this prompt to every settings file. The update at startup removes exactly this text. Any other prompt is kept.
- Logs, the command line and validation errors of the settings file are in English, because they are meant for technical use.

## Consequences

- Tests check that every language contains every text, with the same placeholders. Another test opens every window of the real app in every language.
- The tests always use German. They give the same result on every computer.
- The translations have not been checked by native speakers.
