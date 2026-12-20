using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;

namespace PromptShow.Core
{
    /// <summary>
    /// Interface language (Português / English).
    ///  • Code: Loc.L("texto", "text") picks the right one at call time.
    ///  • XAML: Loc.Apply(window) translates Text/Content/ToolTip/Title/Header in place (and back again),
    ///    remembering each element's original Portuguese text, so a window can switch language live.
    /// </summary>
    public static class Loc
    {
        public static string Lang { get; private set; } = "pt";
        public static bool En => Lang == "en";

        public static event Action? Changed;

        /// <summary>First-run language: the one picked in the installer, else Windows' language.</summary>
        public static string DefaultLanguage
        {
            get
            {
                try
                {
                    using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\PROMPTSHOW");
                    var v = k?.GetValue("InstallLanguage") as string;
                    if (v == "english") return "en";
                    if (v == "portuguese") return "pt";
                }
                catch { }
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt" : "en";
            }
        }

        public static void Set(string? lang)
        {
            var l = lang == "en" ? "en" : "pt";
            if (l == Lang) return;
            Lang = l;
            Changed?.Invoke();
        }

        public static string L(string pt, string en) => En ? en : pt;

        public static string Tr(string pt) => En && Xaml.TryGetValue(pt, out var e) ? e : pt;

        // ---- XAML translation -------------------------------------------------------------
        private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, string>> Originals = new();

        public static void Apply(DependencyObject root)
        {
            try { Walk(root, 0); } catch (Exception ex) { Log.Error("Loc.Apply", ex); }
        }

        private static void Walk(object node, int depth)
        {
            if (depth > 200 || node is not DependencyObject d) return;

            switch (d)
            {
                case Window w: Translate(w, Window.TitleProperty); break;
                case Run r: Translate(r, Run.TextProperty); break;
                case TextBlock tb:
                    if (tb.Inlines.Count <= 1 && !BindingOperations.IsDataBound(tb, TextBlock.TextProperty)) Translate(tb, TextBlock.TextProperty);
                    break;
                case HeaderedContentControl hc: Translate(hc, HeaderedContentControl.HeaderProperty); break;
                case HeaderedItemsControl hi: Translate(hi, HeaderedItemsControl.HeaderProperty); break;
            }
            if (d is ContentControl cc && cc is not Window && cc.Content is string) Translate(cc, ContentControl.ContentProperty);
            if (d is FrameworkElement fe && fe.ToolTip is string) Translate(fe, FrameworkElement.ToolTipProperty);

            if (d is TextBlock t2 && t2.Inlines.Count <= 1) return;
            foreach (var child in LogicalTreeHelper.GetChildren(d))
                Walk(child, depth + 1);
        }

        private static void Translate(DependencyObject d, DependencyProperty p)
        {
            if (BindingOperations.IsDataBound(d, p)) return;
            var map = Originals.GetOrCreateValue(d);
            var current = d.GetValue(p) as string;
            if (map.TryGetValue(p, out var original))
            {
                // the program changed this text after we translated it: that new text wins
                bool ours = current == original || (Xaml.TryGetValue(original, out var en) && current == en);
                if (!ours) { map.Remove(p); original = null; }
            }
            if (original == null)
            {
                if (string.IsNullOrEmpty(current) || !Xaml.ContainsKey(current)) return;
                original = current;
                map[p] = original;
            }
            var value = Tr(original);
            if (!Equals(d.GetValue(p), value)) d.SetValue(p, value);
        }

        private static readonly Dictionary<string, string> Xaml = new()
        {
            ["Definições — PROMPTSHOW"] = "Settings — PROMPTSHOW",
            ["Definições"] = "Settings",
            ["Controladores"] = "Controllers",
            ["O que cada botão faz escolhe-se na janela Controladores (botão no topo), onde também estão o ShuttlePro, o ShuttleXpress e o MIDI, com templates."] = "What each button does is set in the Controllers window (button at the top), which also has ShuttlePro, ShuttleXpress and MIDI, with templates.",
            ["Controladores: teclado, ShuttlePro, comando Xbox, MIDI — com templates"] = "Controllers: keyboard, ShuttlePro, Xbox controller, MIDI — with templates",
            ["Geral"] = "General",
            ["Reprodução"] = "Playback",
            ["Página e aparência"] = "Page & appearance",
            ["Saídas"] = "Outputs",
            ["Controlo remoto"] = "Remote control",
            ["Seguir a voz"] = "Voice follow",
            ["Teclas e chaves"] = "Keys & jump keys",
            ["Sobre"] = "About",
            ["EDITOR"] = "EDITOR",
            ["Tipo de letra predefinido"] = "Default font",
            ["Tamanho predefinido (px)"] = "Default size (px)",
            ["Ao colar/importar do Word: adaptar as cores ao fundo do teleponto"] = "When pasting/importing from Word: adapt colours to the prompter background",
            ["Ao colar/importar do Word: ajustar o tamanho da letra ao teleponto"] = "When pasting/importing from Word: adjust the font size to the prompter",
            ["Editor ajustado ao teleponto (as linhas partem exatamente como no ecrã)"] = "Editor fitted to the prompter (lines break exactly as on screen)",
            ["Palavras por minuto (estimativa de tempo)"] = "Words per minute (time estimate)",
            ["SEGURANÇA"] = "SAFETY",
            ["Guardar automaticamente a cada (segundos)"] = "Autosave every (seconds)",
            ["Pedir confirmação para sair enquanto está ao vivo"] = "Ask for confirmation before quitting while live",
            ["Se o programa fechar de forma inesperada, ao abrir de novo oferece a recuperação do último guião. Os erros ficam registados em logs."] = "If the program closes unexpectedly, it offers to recover the last script when you open it again. Errors are written to log files.",
            ["Abrir pasta de dados e logs"] = "Open data and logs folder",
            ["APRENDER"] = "LEARN",
            ["Ver a introdução (como usar o PROMPTSHOW)"] = "Show the introduction (how to use PROMPTSHOW)",
            ["ATUALIZAÇÕES"] = "UPDATES",
            ["Ao abrir o programa, procurar atualizações e perguntar se quero instalar"] = "On startup, check for updates and ask whether to install them",
            ["Durante o modo ao vivo ou com saídas ligadas nunca aparece nenhuma janela: só um aviso discreto na barra de estado."] = "While live or with outputs on, no dialog ever appears: only a discreet note in the status bar.",
            ["Procurar atualizações agora"] = "Check for updates now",
            ["VELOCIDADES (TECLAS 1–9 E TECLADO NUMÉRICO)"] = "SPEEDS (KEYS 1–9 AND NUMPAD)",
            ["Valores em píxeis por segundo da página do teleponto. Durante o ao vivo, carregue no número para mudar logo de velocidade."] = "Values in pixels per second of the prompter page. While live, press the number to change speed instantly.",
            ["px/s"] = "px/s",
            ["Velocidade ao abrir o programa"] = "Speed on startup",
            ["Ajuste fino (teclas + / − e ↑ ↓), px/s"] = "Fine adjustment (keys + / − and ↑ ↓), px/s",
            ["Suavidade ao arrancar/parar"] = "Smooth start/stop",
            ["0 = muda de velocidade instantaneamente. Valores mais baixos = arranques e paragens mais suaves."] = "0 = changes speed instantly. Lower values = smoother starts and stops.",
            ["Avançar/recuar uma linha (Ctrl+↑↓, roda), px"] = "One line forward/back (Ctrl+↑↓, wheel), px",
            ["Contagem decrescente ao começar do início"] = "Countdown when starting from the top",
            ["  segundos (0 = sem contagem)"] = "  seconds (0 = no countdown)",
            ["Parar automaticamente no fim do guião"] = "Stop automatically at the end of the script",
            ["FORMATO DO ECRÃ DO APRESENTADOR"] = "PRESENTER SCREEN FORMAT",
            ["Proporção"] = "Aspect ratio",
            ["Proporção personalizada (largura × altura)"] = "Custom aspect ratio (width × height)",
            ["Ex.: telemóvel na vertical = 9:16. Cada saída pode ainda ter a sua área útil própria (Saídas › Área útil)."] = "E.g. a phone held upright = 9:16. Each output can also have its own safe area (Outputs › Safe area).",
            ["TEXTO"] = "TEXT",
            ["Margens laterais"] = "Side margins",
            ["Escala do texto no teleponto"] = "Text scale on the prompter",
            ["Cor de fundo"] = "Background colour",
            ["Escolher…"] = "Choose…",
            ["Mostrar as barras coloridas das chaves no ecrã do apresentador"] = "Show the jump keys' coloured bars on the presenter's screen",
            ["LINHA DE LEITURA"] = "READING LINE",
            ["Posição (a partir do topo)"] = "Position (from the top)",
            ["Mostrar linha de leitura"] = "Show reading line",
            ["Mostrar seta de leitura"] = "Show reading arrow",
            ["Cor da linha/seta"] = "Line/arrow colour",
            ["Ecrã/HDMI = ecrã inteiro num monitor (inclui saídas HDMI/SDI de placas que aparecem como monitor). Janela = para testes. NDI = fonte de rede (precisa do NDI Runtime). Blackmagic DeckLink: a seguir."] = "Screen/HDMI = fullscreen on a monitor (includes HDMI/SDI cards that show up as a display). Window = for testing. NDI = network source (needs the NDI Runtime). Blackmagic = DeckLink/UltraStudio SDI or HDMI.",
            ["+ Ecrã/HDMI"] = "+ Screen/HDMI",
            ["+ Janela"] = "+ Window",
            ["+ NDI"] = "+ NDI",
            ["+ Blackmagic"] = "+ Blackmagic",
            ["Remover"] = "Remove",
            ["Nome"] = "Name",
            ["Tipo"] = "Type",
            ["Saída ativa"] = "Output enabled",
            ["Ecrã"] = "Screen",
            ["Identificar"] = "Identify",
            ["Sempre por cima das outras janelas"] = "Always on top of other windows",
            ["Nome da fonte NDI"] = "NDI source name",
            ["Resolução"] = "Resolution",
            ["Imagens por segundo"] = "Frames per second",
            ["Precisa do NDI Runtime ou NDI Tools instalado (gratuito, ndi.video). Pode receber esta fonte no OBS, vMix, Resolume, Studio Monitor, ou num telemóvel/tablet com NDI."] = "Needs the NDI Runtime or NDI Tools installed (free, ndi.video). You can receive this source in OBS, vMix, Resolume, Studio Monitor, or on a phone/tablet with NDI.",
            ["Placa Blackmagic"] = "Blackmagic card",
            ["Procurar placas"] = "Find cards",
            ["Formato de vídeo"] = "Video format",
            ["Precisa do Blackmagic Desktop Video 12 ou mais recente. Deixe a placa em branco para usar a primeira. O formato tem de ser igual ao da mesa/monitor que recebe o sinal."] = "Needs Blackmagic Desktop Video 12 or newer. Leave the card empty to use the first one. The format must match the switcher/monitor receiving the signal.",
            ["IMAGEM"] = "PICTURE",
            ["Espelho horizontal (esquerda ↔ direita) — teleponto com vidro"] = "Horizontal mirror (left ↔ right) — prompter with glass",
            ["Espelho vertical (cima ↔ baixo)"] = "Vertical mirror (top ↔ bottom)",
            ["Rotação"] = "Rotation",
            ["  graus"] = "  degrees",
            ["ÁREA ÚTIL (MARGENS EM % DO ECRÃ)"] = "SAFE AREA (MARGINS IN % OF THE SCREEN)",
            ["Esquerda"] = "Left",
            ["Direita"] = "Right",
            ["Cima"] = "Top",
            ["Baixo"] = "Bottom",
            ["Limita a zona onde aparece o texto: por exemplo, um telemóvel encostado a um monitor, ou um monitor parcialmente tapado."] = "Limits where the text appears: for example a phone resting against a monitor, or a partly covered monitor.",
            ["Adicione uma saída à esquerda."] = "Add an output on the left.",
            ["TELEMÓVEL, COMPANION (HTTP) E OSC"] = "PHONE, COMPANION (HTTP) AND OSC",
            ["Ativar controlo remoto"] = "Enable remote control",
            ["Porta HTTP (telemóvel e Companion)"] = "HTTP port (phone and Companion)",
            ["Porta OSC (UDP)"] = "OSC port (UDP)",
            ["COMANDO NO TELEMÓVEL"] = "PHONE REMOTE",
            ["Com o telemóvel na mesma rede, abra no browser um destes endereços (pode adicionar ao ecrã principal):"] = "With the phone on the same network, open one of these addresses in the browser (you can add it to the home screen):",
            ["BITFOCUS COMPANION"] = "BITFOCUS COMPANION",
            ["Módulo Generic HTTP (GET ou POST) em http://IP:porta/api/…  ou  Generic OSC em /promptshow/…  com os comandos:"] = "Generic HTTP module (GET or POST) at http://IP:port/api/…  or  Generic OSC at /promptshow/…  with the commands:",
            ["toggle · play · pause · forward · reverse · faster · slower · speed/1…9 · speed/set/120 · start · end · line/back · line/forward · screen/back · screen/forward · marker/1…N · marker/next · marker/prev · blackout · blackout/on · blackout/off · live · live/on · live/off · outputs/on · outputs/off · cursor · position/50 · state (GET /api/state → JSON para feedback)"] = "toggle · play · pause · forward · reverse · faster · slower · speed/1…9 · speed/set/120 · start · end · line/back · line/forward · screen/back · screen/forward · marker/1…N · marker/next · marker/prev · blackout · blackout/on · blackout/off · live · live/on · live/off · outputs/on · outputs/off · voice/on · voice/off · cursor · position/50 · state (GET /api/state → JSON for feedback)",
            ["Em OSC o número vai como argumento: /promptshow/speed 3, /promptshow/marker 2, /promptshow/blackout 1. Se a firewall do Windows perguntar, permita o acesso em redes privadas."] = "In OSC the number goes as an argument: /promptshow/speed 3, /promptshow/marker 2, /promptshow/blackout 1. If Windows Firewall asks, allow access on private networks.",
            ["COMANDO DE JOGOS (XBOX / XINPUT)"] = "GAMEPAD (XBOX / XINPUT)",
            ["Usar comando de jogos"] = "Use a gamepad",
                        ["O programa ouve o apresentador, percebe em que frase do guião ele está e mexe o texto sozinho. Se ele parar de falar, o texto para; se improvisar, o texto espera. Qualquer tecla de transporte (Espaço, setas) devolve-lhe o controlo manual."] = "The program listens to the presenter, works out which sentence of the script they are on and moves the text by itself. If they stop talking, the text stops; if they improvise, the text waits. Any transport key (Space, arrows) gives you manual control back.",
            ["Ativar seguir a voz (tecla F7 liga e desliga)"] = "Enable voice follow (F7 turns it on and off)",
            ["Descarregar agora"] = "Download now",
            ["Apagar ficheiros de voz"] = "Delete voice files",
            ["Nada é descarregado enquanto esta opção estiver desligada. Ao ativar, aparece uma janela com o progresso de cada download (motor Vosk + modelo da língua, cerca de 60 MB no total). Depois funciona sem internet."] = "Nothing is downloaded while this option is off. When you enable it, a window shows the progress of each download (Vosk engine + language model, about 60 MB in total). After that it works offline.",
            ["ÁUDIO"] = "AUDIO",
            ["Língua do apresentador"] = "Presenter's language",
            ["Microfone / entrada de áudio"] = "Microphone / audio input",
            ["Suavidade do movimento"] = "Movement smoothness",
            ["Valores baixos = movimento mais suave; valores altos = acompanha a voz mais depressa."] = "Low values = smoother movement; high values = follows the voice faster.",
            ["DICAS"] = "TIPS",
            ["•  Use o microfone do próprio apresentador (lapela ou headset), não o som da sala.\n•  Aplausos e música alta fazem o texto parar: é normal, retoma quando ele voltar a falar.\n•  O reconhecimento só conhece as palavras do guião, por isso é muito mais certeiro do que um ditado normal.\n•  Pelo Companion: /api/voice/on e /api/voice/off."] = "•  Use the presenter's own microphone (lavalier or headset), not the room sound.\n•  Applause and loud music make the text stop: that's normal, it resumes when they speak again.\n•  Recognition only knows the script's words, so it is much more accurate than normal dictation.\n•  From Companion: /api/voice/on and /api/voice/off.",
            ["Clique em Gravar e carregue na tecla (também funciona com pedais e comandos que simulam teclado). Pode ter várias teclas para a mesma ação, separadas por |  — ex.: Space|NumPad0"] = "Click Record and press the key (also works with pedals and remotes that act as a keyboard). An action can have several keys, separated by |  — e.g. Space|NumPad0",
            ["Gravar"] = "Record",
            ["Repor tecla original"] = "Restore original key",
            ["CHAVES DO GUIÃO ATUAL"] = "JUMP KEYS IN THE CURRENT SCRIPT",
            ["As chaves usam sempre Shift + tecla e criam-se no próprio guião (cursor no parágrafo + Ctrl+K)."] = "Jump keys always use Shift + key and are created in the script itself (cursor in the paragraph + Ctrl+K).",
            ["Teleponto profissional para eventos, conferências e televisão."] = "Professional teleprompter for events, conferences and television.",
            ["Desenvolvido por "] = "Developed by ",
            ["Parte do "] = "Part of ",
            ["Procurar atualizações"] = "Check for updates",
            ["Ver a introdução"] = "Show the introduction",
            ["Repor predefinições"] = "Restore defaults",
            ["Cancelar"] = "Cancel",
            ["Guardar"] = "Save",
            ["  ·  sem título"] = "  ·  untitled",
            ["Novo guião (Ctrl+N)"] = "New script (Ctrl+N)",
            ["Novo"] = "New",
            ["Abrir guião (Ctrl+O)"] = "Open script (Ctrl+O)",
            ["Abrir"] = "Open",
            ["Guardar (Ctrl+S)"] = "Save (Ctrl+S)",
            ["Guardar como… (Ctrl+Shift+S)"] = "Save as… (Ctrl+Shift+S)",
            ["Guardar como"] = "Save as",
            ["Importar Word (.docx), RTF ou texto"] = "Import Word (.docx), RTF, PDF or text",
            ["Importar"] = "Import",
            ["Exportar para RTF ou texto"] = "Export to RTF or text",
            ["Exportar"] = "Export",
            ["Modo ao vivo: o teclado controla o teleponto e o editor fica protegido (F5)"] = "Live mode: the keyboard drives the prompter and the editor is protected (F5)",
            ["AO VIVO  (F5)"] = "LIVE  (F5)",
            ["Ligar/desligar todas as saídas (F8)"] = "Turn all outputs on/off (F8)",
            ["SAÍDAS  (F8)"] = "OUTPUTS  (F8)",
            ["Seguir a voz do apresentador (F7). O motor só é descarregado quando ativar."] = "Follow the presenter's voice (F7). The engine is only downloaded when you enable it.",
            ["VOZ  (F7)"] = "VOICE  (F7)",
            ["Introdução: como usar o PROMPTSHOW"] = "Introduction: how to use PROMPTSHOW",
            ["Desfazer (Ctrl+Z)"] = "Undo (Ctrl+Z)",
            ["Refazer (Ctrl+Y)"] = "Redo (Ctrl+Y)",
            ["Tipo de letra"] = "Font",
            ["Tamanho (Enter para aplicar)"] = "Size (Enter to apply)",
            ["Diminuir letra (Ctrl+[)"] = "Smaller text (Ctrl+[)",
            ["Aumentar letra (Ctrl+])"] = "Bigger text (Ctrl+])",
            ["Negrito (Ctrl+B)"] = "Bold (Ctrl+B)",
            ["Itálico (Ctrl+I)"] = "Italic (Ctrl+I)",
            ["Sublinhado (Ctrl+U)"] = "Underline (Ctrl+U)",
            ["Cor do texto"] = "Text colour",
            ["Cor de realce (fundo do texto)"] = "Highlight colour (text background)",
            ["Limpar formatação"] = "Clear formatting",
            ["Alinhar à esquerda (Ctrl+L)"] = "Align left (Ctrl+L)",
            ["Centrar (Ctrl+E)"] = "Center (Ctrl+E)",
            ["Alinhar à direita (Ctrl+R)"] = "Align right (Ctrl+R)",
            ["Justificar (Ctrl+J)"] = "Justify (Ctrl+J)",
            ["Marcadores"] = "Bullets",
            ["Numeração"] = "Numbering",
            ["Espaçamento entre linhas"] = "Line spacing",
            ["Espaço depois do parágrafo"] = "Space after paragraph",
            ["MAIÚSCULAS / minúsculas na seleção"] = "UPPER / lower case for the selection",
            ["Criar chave neste parágrafo (Ctrl+K)"] = "Create a jump key on this paragraph (Ctrl+K)",
            ["Chave"] = "Jump key",
            ["Nota técnica: o parágrafo aparece só no editor, nunca no teleponto (Ctrl+M)"] = "Technical note: the paragraph shows only in the editor, never on the prompter (Ctrl+M)",
            ["Nota"] = "Note",
            ["Procurar e substituir (Ctrl+F / Ctrl+H)"] = "Find and replace (Ctrl+F / Ctrl+H)",
            ["Zoom"] = "Zoom",
            ["Ajustar ao teleponto = as linhas partem exatamente como no ecrã do apresentador"] = "Fit to prompter = lines break exactly as on the presenter's screen",
            ["AO VIVO — editor protegido (F5 para editar)"] = "LIVE — editor protected (F5 to edit)",
            ["PRÉ-VISUALIZAÇÃO DO TELEPONTO"] = "PROMPTER PREVIEW",
            ["Clique para dar foco ao teleponto · roda do rato = mover"] = "Click to focus the prompter · mouse wheel = move",
            ["Início (Home)"] = "Top (Home)",
            ["Andar para trás (←)"] = "Scroll back (←)",
            ["Reproduzir / pausa (Espaço)"] = "Play / pause (Space)",
            ["Andar para a frente (→)"] = "Scroll forward (→)",
            ["Fim (End)"] = "End (End)",
            ["Saltar para onde está o cursor do editor (F6)"] = "Jump to the editor's cursor (F6)",
            ["Velocidade"] = "Speed",
            ["Posição"] = "Position",
            ["DECORRIDO"] = "ELAPSED",
            ["RESTANTE"] = "REMAINING",
            ["RELÓGIO"] = "CLOCK",
            ["CHAVES"] = "JUMP KEYS",
            ["Nova chave no parágrafo do cursor (Ctrl+K)"] = "New jump key on the cursor's paragraph (Ctrl+K)",
            ["Editar chave"] = "Edit jump key",
            ["Apagar chave"] = "Delete jump key",
            ["Ao vivo: Shift + tecla da chave salta logo para ela. Clique numa chave para saltar."] = "Live: Shift + the key's letter jumps straight to it. Click a key to jump.",
            ["Ainda não há chaves.\nPonha o cursor num parágrafo e carregue em Ctrl+K."] = "No jump keys yet.\nPut the cursor in a paragraph and press Ctrl+K.",
            ["Idioma / Language"] = "Idioma / Language",
            ["IDIOMA"] = "LANGUAGE",
            ["O programa muda logo de idioma."] = "The program switches language straight away.",
        };
    }
}
