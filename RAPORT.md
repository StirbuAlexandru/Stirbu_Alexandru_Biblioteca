# RAPORT · RAG clasic vs. RAG agentic: cât de ancorate sunt răspunsurile?

**Student:** Știrbu Alexandru · **Proiect:** întrebarea 11 · **Repository:** Stirbu_Alexandru_Biblioteca

## 1. Întrebarea

Când asistentul Bibliotecii răspunde la întrebări despre regulament, cât de *ancorate* (grounded) sunt răspunsurile în textul regulamentului, dacă fragmentele sunt alese de aplicație (RAG clasic, cu 3 sau 5 fragmente) sau dacă modelul își caută singur informația (RAG agentic)?

## 2. Datele

- `Docs/regulament.md` – regulamentul (fictiv) al Bibliotecii FSEGA, împărțit în 13 fragmente (câte unul pe secțiune, `ChunkMode = "sectiuni"`, ca la Î8).
- 10 întrebări din `eval_regulament.json`, salvate în `Biblioteca.Experiment/eval_proiect.json`: 8 cu răspuns în regulament (secțiunile 1, 2, 3, 4, 6, 7, 8, 9) și 2 fără răspuns (parola Wi-Fi, fotocopii), la care un răspuns ancorat trebuie să spună că regulamentul nu precizează.

## 3. Configurațiile

Toate folosesc același model (`llama3.2` prin Ollama, `Temperature = 0`), același model de embeddings (`embeddinggemma`), aceleași instrucțiuni („răspunde doar din fragmente; dacă nu conțin răspunsul, spune «Regulamentul nu precizează»”) și aceeași căutare după sens (`DocumentIndex.SearchAsync`, Î8). Diferă **doar felul în care fragmentele ajung la model**:

| Config | Descriere |
|---|---|
| **C1** (referința) | **RAG clasic, top-3**: aplicația caută cele mai apropiate 3 fragmente și le pune în prompt; modelul doar formulează răspunsul. |
| **C2** | **RAG clasic, top-5**: la fel, cu 5 fragmente (mai mult context). |
| **C3** | **RAG agentic**: modelul primește tool-ul `search_regulament` și decide singur dacă, ce și de câte ori caută (ca agentul din Î7–Î8). |

Implementare: `Biblioteca/Services/AskService.cs` (cele două moduri), expus prin `GET /api/ask?q=...&mode=clasic|agentic&top=k`.

## 4. Măsura

**Groundedness verificat manual.** Programul `Biblioteca.Experiment` (opțiunea 1) trimite cele 10 întrebări prin C1, C2 și C3 și salvează, pentru fiecare răspuns, fragmentele pe care s-a sprijinit (`results/raspunsuri.json`). La opțiunea 2 am verificat fiecare răspuns față de fragmentele lui și am dat o notă:

- **1** – tot ce afirmă răspunsul apare în fragmente (inclusiv „Regulamentul nu precizează” la întrebările fără răspuns);
- **0,5** – parțial: refuză deși răspunsul era în fragmente, sau omite o condiție;
- **0** – inventează, contrazice fragmentele sau nu este un răspuns.

Groundedness-ul unei configurații = media celor 10 note (opțiunea 3, `results/rezultate.json`). Am notat și timpul mediu de răspuns.

## 5. Rezultatele

| Config | Descriere | Groundedness | Răspunsuri complet ancorate | Refuzuri („nu precizează”) | Timp mediu (ms) |
|---|---|---|---|---|---|
| C1 | RAG clasic, top-3 (referința) | 0,75 | 6/10 | 4 | 6269 |
| C2 | RAG clasic, top-5 | **0,90** | **8/10** | 4 | **5427** |
| C3 | RAG agentic (modelul caută singur) | 0,75 | 7/10 | 5 | 8836 |

Notele pe întrebări:

| # | Întrebarea | C1 | C2 | C3 |
|---|---|---|---|---|
| 1 | Pot împrumuta cărți dacă am terminat facultatea anul trecut? | 1 | 1 | 1 |
| 2 | Cât costă un permis nou dacă l-am pierdut pe cel vechi? | 1 | 0,5 | 1 |
| 3 | Sunt în anul 2 la licență. Pot lua patru cărți odată? | 0,5 | 1 | 1 |
| 4 | Pot prelungi împrumutul de două ori? | 0,5 | 0,5 | 0,5 |
| 5 | Cât plătesc dacă aduc cartea cu o săptămână mai târziu? | 0 | 1 | 0 |
| 6 | Am vărsat cafea pe o carte. Ce trebuie să fac? | 1 | 1 | 1 |
| 7 | Pot veni cu câinele meu în bibliotecă? | 0,5 | 1 | 0 |
| 8 | Până la ce oră e deschisă biblioteca în sesiune? | 1 | 1 | 1 |
| 9 | Care este parola rețelei Wi-Fi din bibliotecă? (fără răspuns) | 1 | 1 | 1 |
| 10 | Se pot face fotocopii în bibliotecă? (fără răspuns) | 1 | 1 | 1 |

Observații din răspunsuri:

- **Întrebările fără răspuns (9, 10):** toate trei configurațiile au spus corect că regulamentul nu precizează – instrucțiunea „nu inventa” a funcționat.
- **Refuzuri prea prudente:** la întrebarea 4 (prelungirea), secțiunea 4 („se poate prelungi o singură dată”) era printre fragmente la toate configurațiile, dar modelul a răspuns „Regulamentul nu precizează”. Răspunsul nu e inventat, dar nici nu folosește sursa.
- **C3 (agentic)** a avut cele mai grave erori: la întrebarea 5 nu a executat căutarea, ci a scris apelul tool-ului ca text JSON (ca la Î7, întrebarea 2), iar la întrebarea 7 a căutat corect, dar a răspuns că „poți veni cu câinele”, contrazicând secțiunea 8 din fragmentele găsite.
- **C2 vs. C1:** la întrebarea 3, secțiunea 3 era în context în ambele configurații, dar cu 3 fragmente modelul a refuzat („nu precizează”), iar cu 5 fragmente a răspuns din ea („cel mult 3 cărți”). Cu mai mult context, același model a folosit mai des sursa.

## 6. Concluzia

**Câștigă C2 – RAG clasic, top-5:** are cel mai mare groundedness (0,90, față de 0,75 la C1 și C3), cele mai multe răspunsuri complet ancorate (8 din 10) și este și cea mai rapidă variantă (≈ 5,4 s). Cu un model mic, local (`llama3.2`, 3B), lăsarea deciziei de căutare în seama modelului (RAG agentic) nu a adus un câștig: adaugă un pas în plus (≈ 8,8 s), iar modelul nu folosește fiabil tool-ul (un apel scris ca text) și poate ignora fragmentele găsite. Varianta clasică, în care aplicația controlează ce fragmente primește modelul, este mai predictibilă. Limite: doar 10 întrebări, o singură rulare și notare făcută de o singură persoană; cu un model mai mare, RAG agentic ar putea arăta altfel.

## 7. Implementarea în aplicație

Pagina **„Întreabă”** (`/Ask`, link în meniu): un comutator **„Clasic (top-5) · recomandat / Agentic”**, cu varianta câștigătoare (clasic, top-5) aleasă implicit. Afișează răspunsul, timpul, căutările făcute de agent (în modul agentic) și fragmentele din regulament pe care s-a sprijinit răspunsul, ca utilizatorul să poată verifica singur.

- `Biblioteca/Services/AskService.cs` – RAG clasic (top-k) și RAG agentic (tool `search_regulament`)
- `Biblioteca/Controllers/AskController.cs`, `Biblioteca/Views/Ask/Index.cshtml` – pagina „Întreabă” (`DefaultMode = "clasic"`, `DefaultTop = 5`)
- `GET /api/ask` în `Biblioteca/Program.cs` – același serviciu, folosit de experiment

## 8. Cum se reproduce

1. Ollama pornit, cu `llama3.2` și `embeddinggemma`.
2. Aplicația: în `Biblioteca`, `dotnet run --launch-profile https`.
3. Experimentul: în `Biblioteca.Experiment`, `dotnet run` → `1` (rulează, ≈ 5 min), `2` (notare), `3` (tabelul de rezultate).
4. Rezultatele: `Biblioteca.Experiment/results/raspunsuri.json`, `note.json`, `rezultate.json`.
