using System;
using System.Collections.Generic;
using System.Globalization;

namespace MiniWin;

/// <summary>
/// Translations. The source text is Portuguese (PT-BR); <see cref="T"/> returns English or Spanish
/// when that is the active language, and the text itself when there is no translation.
/// </summary>
public static class L
{
    public static readonly string[] Codes = { "auto", "en", "pt", "es" };
    public static readonly string[] Names = { "Automático (do Windows)", "English", "Português (Brasil)", "Español" };

    /// <summary>"pt", "en" or "es".</summary>
    public static string Lang { get; private set; } = "pt";

    public static void Init(string? setting)
    {
        string s = (setting ?? "auto").Trim().ToLowerInvariant();
        if (s.StartsWith("pt")) Lang = "pt";
        else if (s.StartsWith("es")) Lang = "es";
        else if (s.StartsWith("en")) Lang = "en";
        else
        {
            string ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Lang = ui == "pt" ? "pt" : ui == "es" ? "es" : "en";
        }
    }

    /// <summary>Culture of the active language (weekday and date in the panel).</summary>
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Lang == "pt" ? "pt-BR" : Lang == "es" ? "es-ES" : "en-US");

    public static string T(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        if (Lang == "pt") return s!;
        if (map.TryGetValue(s!, out var t)) return Lang == "en" ? t.en : t.es;

        // "… N" and "… N (no follow)": translates the text and keeps the number
        const string silent = " (sem seguir)";
        string core = s!, tail = "";
        if (core.EndsWith(silent)) { core = core.Substring(0, core.Length - silent.Length); tail = Lang == "en" ? " (without following)" : " (sin seguir)"; }
        int i = core.Length;
        while (i > 0 && char.IsDigit(core[i - 1])) i--;
        if (i < core.Length && i > 1 && core[i - 1] == ' ' && map.TryGetValue(core.Substring(0, i - 1), out t))
            return (Lang == "en" ? t.en : t.es) + core.Substring(i - 1) + tail;
        return s!;
    }

    static readonly Dictionary<string, (string en, string es)> map = new()
    {
        // on-screen notices
        ["MiniWin pausado"] = ("MiniWin paused", "MiniWin en pausa"),
        ["MiniWin ativo"] = ("MiniWin active", "MiniWin activo"),
        ["Área total: ligada"] = ("Full area: on", "Área total: activada"),
        ["Área total: desligada"] = ("Full area: off", "Área total: desactivada"),
        ["Config recarregada"] = ("Config reloaded", "Configuración recargada"),
        ["Largura salva"] = ("Width saved", "Ancho guardado"),
        // button panel
        ["Abrir um app"] = ("Open an app", "Abrir una app"),
        ["Volume"] = ("Volume", "Volumen"),
        ["Sistema"] = ("System", "Sistema"),
        ["Sem data"] = ("No date", "Sin fecha"),
        ["Quando"] = ("When", "Cuándo"),
        ["Hora"] = ("Hour", "Hora"),
        ["Minuto"] = ("Minute", "Minuto"),
        ["Roda do mouse ajusta"] = ("Mouse wheel adjusts", "La rueda del ratón ajusta"),
        ["Alarme"] = ("Alarm", "Alarma"),
        ["Alarme: clique para ligar ou desligar"] = ("Alarm: click to turn on or off", "Alarma: clic para activar o desactivar"),
        ["Data e hora: clique para mudar"] = ("Date and time: click to change", "Fecha y hora: clic para cambiar"),
        ["Quando? (14:30 · amanhã 9h · 25/12 14:30 · +30m · vazio = sem data)"] = ("When? (14:30 · tomorrow 9am · 12/25 14:30 · +30m · empty = no date)", "¿Cuándo? (14:30 · mañana 9h · 25/12 14:30 · +30m · vacío = sin fecha)"),
        ["Não entendi a data"] = ("Could not understand the date", "No entendí la fecha"),
        ["Todos os apps"] = ("All apps", "Todas las apps"),
        ["Mais usados"] = ("Most used", "Más usados"),
        ["Desenvolvimento"] = ("Development", "Desarrollo"),
        ["Criação e mídia"] = ("Creative & media", "Creación y medios"),
        ["Jogos"] = ("Games", "Juegos"),
        ["Trabalho"] = ("Work", "Trabajo"),
        ["Carregando"] = ("Charging", "Cargando"),
        ["Carga completa"] = ("Fully charged", "Carga completa"),
        ["Na tomada"] = ("Plugged in", "Enchufado"),
        ["Na bateria"] = ("On battery", "Con batería"),
        ["até encher"] = ("to full", "para llenar"),
        ["restantes"] = ("left", "restantes"),
        ["Capacidade"] = ("Capacity", "Capacidad"),
        ["Saúde"] = ("Health", "Salud"),
        ["ciclos"] = ("cycles", "ciclos"),
        ["Carregando a"] = ("Charging at", "Cargando a"),
        ["Consumo"] = ("Draw", "Consumo"),
        ["Últimas 24 horas"] = ("Last 24 hours", "Últimas 24 horas"),
        ["Claro = na tomada · apagado = na bateria · fio = tela ligada"] = ("Bright = plugged in · dim = on battery · line = screen on", "Claro = enchufado · tenue = con batería · línea = pantalla encendida"),
        ["Tela ligada (24 h)"] = ("Screen on (24 h)", "Pantalla encendida (24 h)"),
        ["Usado (24 h)"] = ("Used (24 h)", "Usado (24 h)"),
        ["Último repouso"] = ("Last sleep", "Última suspensión"),
        ["Processador"] = ("Processor", "Procesador"),
        ["Memória"] = ("Memory", "Memoria"),
        ["Placa de vídeo"] = ("Graphics card", "Tarjeta gráfica"),
        ["Memória de vídeo"] = ("Video memory", "Memoria de vídeo"),
        ["ventoinha"] = ("fan", "ventilador"),
        ["Discos"] = ("Disks", "Discos"),
        ["Ligado há"] = ("Uptime", "Encendido hace"),
        ["núcleos"] = ("cores", "núcleos"),
        ["Explorador de Arquivos"] = ("File Explorer", "Explorador de archivos"),
        ["Bandeja"] = ("Tray", "Bandeja"),
        ["Atualização disponível"] = ("Update available", "Actualización disponible"),
        ["clique para baixar"] = ("click to download", "haz clic para descargar"),
        ["Nova versão do MiniWin"] = ("New MiniWin version", "Nueva versión de MiniWin"),
        ["Tema"] = ("Theme", "Tema"),
        ["Escuro"] = ("Dark", "Oscuro"),
        ["Claro"] = ("Light", "Claro"),
        ["Automático"] = ("Automatic", "Automático"),
        ["Baixando a atualização…"] = ("Downloading the update…", "Descargando la actualización…"),
        ["Instalando a atualização…"] = ("Installing the update…", "Instalando la actualización…"),
        ["Não foi possível baixar a atualização"] = ("Couldn't download the update", "No se pudo descargar la actualización"),
        ["clique para atualizar"] = ("click to update", "haz clic para actualizar"),
        ["Transparente"] = ("Clear", "Transparente"),
        ["Pérola"] = ("Pearl", "Perla"),
        ["Fosco"] = ("Frosted", "Esmerilado"),
        ["Líquido"] = ("Liquid", "Líquido"),
        ["Buscar apps…"] = ("Search apps…", "Buscar apps…"),
        ["Enter abre   ·   Botão direito fixa no painel   ·   Esc fecha"] = ("Enter opens   ·   Right-click pins to the panel   ·   Esc closes", "Enter abre   ·   Clic derecho fija en el panel   ·   Esc cierra"),
        ["Arraste para ordenar, botão direito remove"] = ("Drag to reorder, right-click removes", "Arrastra para ordenar, clic derecho quita"),
        ["Nota"] = ("Note", "Nota"),
        ["Salvar"] = ("Save", "Guardar"),
        ["Cancelar"] = ("Cancel", "Cancelar"),
        ["Ctrl+Enter salva"] = ("Ctrl+Enter saves", "Ctrl+Enter guarda"),
        ["Esc cancela"] = ("Esc cancels", "Esc cancela"),
        ["Pareados"] = ("Paired", "Emparejados"),
        ["Disponíveis"] = ("Available", "Disponibles"),
        ["Procurando aparelhos…"] = ("Scanning for devices…", "Buscando dispositivos…"),
        ["Parear"] = ("Pair", "Emparejar"),
        ["Pareando… confirme na tela do Windows"] = ("Pairing… confirm on the Windows prompt", "Emparejando… confirma en el aviso de Windows"),
        ["Agora"] = ("Now", "Ahora"),
        ["Calendário"] = ("Calendar", "Calendario"),
        ["Tocando agora"] = ("Now playing", "Reproduciendo"),
        ["Anterior"] = ("Previous", "Anterior"),
        ["Tocar / pausar"] = ("Play / pause", "Reproducir / pausar"),
        ["Próxima"] = ("Next", "Siguiente"),
        ["Uso de CPU e memória"] = ("CPU and memory usage", "Uso de CPU y memoria"),
        ["Teclado"] = ("Keyboard", "Teclado"),
        ["Timer de foco"] = ("Focus timer", "Temporizador de enfoque"),
        ["Iniciar"] = ("Start", "Iniciar"),
        ["Pausar foco"] = ("Pause", "Pausar"),
        ["Continuar"] = ("Resume", "Continuar"),
        ["Recomeçar"] = ("Restart timer", "Reiniciar temporizador"),
        ["pausado "] = ("paused ", "en pausa "),
        ["Foco concluído!"] = ("Focus done!", "¡Enfoque terminado!"),
        ["Tarefas"] = ("To-dos", "Tareas"),
        ["Nova tarefa"] = ("New to-do", "Nueva tarea"),
        ["Notas"] = ("Notes", "Notas"),
        ["Nova nota"] = ("New note", "Nueva nota"),
        ["Clima: clique para escolher a cidade"] = ("Weather: click to choose the city", "Clima: clic para elegir la ciudad"),
        ["Clima: carregando…"] = ("Weather: loading…", "Clima: cargando…"),
        ["Cidade do clima (vazio = automático, off = desligar)"] = ("City for the weather (empty = automatic, off = turn off)", "Ciudad del clima (vacío = automático, off = apagar)"),
        ["Local atual"] = ("Current location", "Ubicación actual"),
        ["Clima: sem localização — clique e digite a cidade"] = ("Weather: no location — click and type the city", "Clima: sin ubicación — haz clic y escribe la ciudad"),
        ["céu limpo"] = ("clear sky", "cielo despejado"),
        ["poucas nuvens"] = ("few clouds", "pocas nubes"),
        ["nublado"] = ("cloudy", "nublado"),
        ["neblina"] = ("fog", "niebla"),
        ["garoa"] = ("drizzle", "llovizna"),
        ["chuva"] = ("rain", "lluvia"),
        ["neve"] = ("snow", "nieve"),
        ["tempestade"] = ("thunderstorm", "tormenta"),
        ["Saída de áudio"] = ("Audio output", "Salida de audio"),
        ["Volume por app"] = ("Volume per app", "Volumen por app"),
        ["Tela"] = ("Display", "Pantalla"),
        ["Rede"] = ("Network", "Red"),
        ["Perfil de energia"] = ("Power profile", "Perfil de energía"),
        ["Clique: mudo"] = ("Click: mute", "Clic: silenciar"),
        ["Ligado"] = ("On", "Encendido"),
        ["Desligado"] = ("Off", "Apagado"),
        ["Manter esta configuração de tela? Ela volta sozinha em 12 segundos."] = ("Keep this display setting? It reverts by itself in 12 seconds.", "¿Mantener esta configuración de pantalla? Vuelve sola en 12 segundos."),
        ["Saída"] = ("Output", "Salida"),
        ["Desconectado"] = ("Not connected", "Desconectado"),
        ["Procurando redes…"] = ("Scanning for networks…", "Buscando redes…"),
        ["Senha de "] = ("Password for ", "Contraseña de "),
        ["Não conectou. Confira a senha."] = ("Could not connect. Check the password.", "No se conectó. Revisa la contraseña."),
        ["Rede corporativa: conecte pelas Configurações do Windows."] = ("Enterprise network: connect from Windows Settings.", "Red corporativa: conéctate desde Configuración de Windows."),
        ["Microfone"] = ("Microphone", "Micrófono"),
        ["Brilho"] = ("Brightness", "Brillo"),
        ["Mudo"] = ("Muted", "Silencio"),
        ["Economia"] = ("Saver", "Ahorro"),
        ["Equilibrado"] = ("Balanced", "Equilibrado"),
        ["Desempenho"] = ("Performance", "Rendimiento"),
        ["Bateria"] = ("Battery", "Batería"),
        ["Energia"] = ("Power", "Energía"),
        ["Bloquear"] = ("Lock", "Bloquear"),
        ["Suspender"] = ("Sleep", "Suspender"),
        ["Reiniciar"] = ("Restart", "Reiniciar"),
        ["Desligar"] = ("Shut down", "Apagar"),
        ["Reiniciar o computador agora?"] = ("Restart the computer now?", "¿Reiniciar el equipo ahora?"),
        ["Desligar o computador agora?"] = ("Shut down the computer now?", "¿Apagar el equipo ahora?"),
        // launcher
        ["Abrir um app (launcher)"] = ("Open an app (launcher)", "Abrir una app (launcher)"),
        ["Launcher: digite o nome do app e Enter"] = ("Launcher: type the app name and press Enter", "Launcher: escribe el nombre de la app y pulsa Enter"),
        ["Digite para abrir um app"] = ("Type to open an app", "Escribe para abrir una app"),
        ["Carregando apps…"] = ("Loading apps…", "Cargando apps…"),
        ["Executar"] = ("Run", "Ejecutar"),
        // tray menu / right-click
        ["Layout do workspace"] = ("Workspace layout", "Diseño del espacio de trabajo"),
        ["Pausar"] = ("Pause", "Pausar"),
        ["Atalhos…"] = ("Shortcuts…", "Atajos…"),
        ["Abrir config.json"] = ("Open config.json", "Abrir config.json"),
        ["Recarregar config"] = ("Reload config", "Recargar configuración"),
        ["Iniciar com o Windows"] = ("Start with Windows", "Iniciar con Windows"),
        ["Sair (restaura as janelas)"] = ("Quit (restores the windows)", "Salir (restaura las ventanas)"),
        ["Idioma"] = ("Language", "Idioma"),
        ["Automático (do Windows)"] = ("Automatic (from Windows)", "Automático (de Windows)"),
        ["pausado"] = ("paused", "en pausa"),
        // shortcut list
        ["Atalhos"] = ("Shortcuts", "Atajos"),
        ["Win = tecla Windows"] = ("Win = Windows key", "Win = tecla Windows"),
        ["Win + arrastar"] = ("Win + drag", "Win + arrastrar"),
        ["Mover janela com o mouse"] = ("Move window with the mouse", "Mover ventana con el ratón"),
        ["Win + botão direito"] = ("Win + right button", "Win + botón derecho"),
        ["Redimensionar com o mouse"] = ("Resize with the mouse", "Redimensionar con el ratón"),
        ["Botão direito aqui"] = ("Right-click here", "Clic derecho aquí"),
        ["Menu: pausar, config, sair"] = ("Menu: pause, config, quit", "Menú: pausar, configuración, salir"),
        ["setas"] = ("arrows", "flechas"),
        ["Roda"] = ("Wheel", "Rueda"),
        ["Espaço"] = ("Space", "Espacio"),
        ["MiniWin — atalhos (edite em config.json)"] = ("MiniWin — shortcuts (edit them in config.json)", "MiniWin — atajos (edítalos en config.json)"),
        // messages
        ["config.json inválido, usando padrão."] = ("Invalid config.json, using the defaults.", "config.json no válido; se usan los valores predeterminados."),
        ["Outra versão do MiniWin está rodando e não fechou. Feche-a pelo Gerenciador de Tarefas e abra esta de novo."] =
            ("Another version of MiniWin is running and did not close. End it in Task Manager and open this one again.",
             "Otra versión de MiniWin está en ejecución y no se cerró. Ciérrala desde el Administrador de tareas y abre esta de nuevo."),
        // shortcut menu labels
        ["Trazer janela para a área grande"] = ("Bring window to the large area", "Traer ventana al área grande"),
        ["Focar outra janela"] = ("Focus another window", "Enfocar otra ventana"),
        ["Mover janela de lugar"] = ("Move window to another spot", "Mover ventana de lugar"),
        ["Redimensionar janela"] = ("Resize window", "Redimensionar ventana"),
        ["Fechar janela"] = ("Close window", "Cerrar ventana"),
        ["Tela cheia"] = ("Full screen", "Pantalla completa"),
        ["Área total (como F11)"] = ("Full area (like F11)", "Área total (como F11)"),
        ["Soltar / encaixar janela"] = ("Float / tile window", "Soltar / encajar ventana"),
        ["Inverter a divisão"] = ("Flip the split", "Invertir la división"),
        ["Trocar o layout"] = ("Change the layout", "Cambiar el diseño"),
        ["Agrupar em abas"] = ("Group into tabs", "Agrupar en pestañas"),
        ["Ir ao workspace"] = ("Go to workspace", "Ir al espacio de trabajo"),
        ["Levar janela ao workspace"] = ("Send window to workspace", "Llevar ventana al espacio de trabajo"),
        ["Gaveta (scratchpad)"] = ("Drawer (scratchpad)", "Cajón (scratchpad)"),
        ["Terminal suspenso"] = ("Drop-down terminal", "Terminal desplegable"),
        // descriptions (full list in "Shortcuts…")
        ["Alternar: traz a próxima janela para a área grande"] = ("Switch: brings the next window to the large area", "Alternar: trae la siguiente ventana al área grande"),
        ["Alternar no sentido contrário"] = ("Switch in the opposite direction", "Alternar en sentido contrario"),
        ["Alternar flutuante/lado a lado"] = ("Toggle floating/tiled", "Alternar flotante/en mosaico"),
        ["Inverter a divisão (lado a lado / em cima)"] = ("Flip the split (side by side / stacked)", "Invertir la división (lado a lado / arriba)"),
        ["Próximo layout do workspace"] = ("Next workspace layout", "Siguiente diseño del espacio de trabajo"),
        ["Layout anterior do workspace"] = ("Previous workspace layout", "Diseño anterior del espacio de trabajo"),
        ["Agrupar/desagrupar (abas)"] = ("Group/ungroup (tabs)", "Agrupar/desagrupar (pestañas)"),
        ["Mostrar/ocultar scratchpad"] = ("Show/hide scratchpad", "Mostrar/ocultar scratchpad"),
        ["Console Quake"] = ("Quake console", "Consola Quake"),
        ["Mover janela ao scratchpad"] = ("Move window to the scratchpad", "Mover ventana al scratchpad"),
        ["Mover janela ao console Quake"] = ("Move window to the Quake console", "Mover ventana a la consola Quake"),
        ["Largura total (maximizado)"] = ("Full width (maximized)", "Ancho completo (maximizado)"),
        ["Tela cheia no bloco"] = ("Full screen inside the tile", "Pantalla completa dentro del bloque"),
        ["Destacar janela (flutua e fixa no topo)"] = ("Pop window out (floats and stays on top)", "Destacar ventana (flota y queda encima)"),
        ["Minimizar janela"] = ("Minimize window", "Minimizar ventana"),
        ["Janela pseudo"] = ("Pseudo window", "Ventana pseudo"),
        ["Terminal"] = ("Terminal", "Terminal"),
        ["Fechar todas as janelas"] = ("Close all windows", "Cerrar todas las ventanas"),
        ["Último workspace usado"] = ("Last workspace used", "Último espacio de trabajo usado"),
        ["Próximo workspace"] = ("Next workspace", "Siguiente espacio de trabajo"),
        ["Workspace anterior"] = ("Previous workspace", "Espacio de trabajo anterior"),
        ["Tirar janela do grupo"] = ("Take window out of the group", "Sacar ventana del grupo"),
        ["Próxima aba do grupo"] = ("Next tab in the group", "Siguiente pestaña del grupo"),
        ["Aba anterior do grupo"] = ("Previous tab in the group", "Pestaña anterior del grupo"),
        ["Focar próximo monitor"] = ("Focus the next monitor", "Enfocar el siguiente monitor"),
        ["Liga/desliga a área total (esconde a barra de tarefas)"] = ("Turns the full area on/off (hides the taskbar)", "Activa/desactiva el área total (oculta la barra de tareas)"),
        ["Mover janela ao workspace"] = ("Move window to workspace", "Mover ventana al espacio de trabajo"),
    };

    static L()
    {
        // descriptions with a direction
        var dirs = new (string pt, string en, string es)[]
        {
            ("acima", "above", "de arriba"), ("à esquerda", "on the left", "de la izquierda"),
            ("abaixo", "below", "de abajo"), ("à direita", "on the right", "de la derecha"),
        };
        var forms = new (string pt, string en, string es)[]
        {
            ("Focar janela {0}", "Focus the window {0}", "Enfocar la ventana {0}"),
            ("Trocar com a janela {0}", "Swap with the window {0}", "Intercambiar con la ventana {0}"),
            ("Mover janela ao grupo {0}", "Move window into the group {0}", "Mover ventana al grupo {0}"),
            ("Mover janela ao monitor {0}", "Move window to the monitor {0}", "Mover ventana al monitor {0}"),
            ("Mover workspace ao monitor {0}", "Move workspace to the monitor {0}", "Mover espacio de trabajo al monitor {0}"),
        };
        foreach (var f in forms)
            foreach (var d in dirs)
                map[string.Format(f.pt, d.pt)] = (string.Format(f.en, d.en), string.Format(f.es, d.es));
    }
}
