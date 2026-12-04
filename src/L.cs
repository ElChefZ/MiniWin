using System;
using System.Collections.Generic;
using System.Globalization;

namespace MiniWin;

/// <summary>
/// Traduções. O texto de origem é português (PT-BR); <see cref="T"/> devolve inglês ou espanhol
/// quando esse é o idioma ativo, e o próprio texto quando não há tradução.
/// </summary>
public static class L
{
    public static readonly string[] Codes = { "auto", "en", "pt", "es" };
    public static readonly string[] Names = { "Automático (do Windows)", "English", "Português (Brasil)", "Español" };

    /// <summary>"pt", "en" ou "es".</summary>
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

    public static string T(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        if (Lang == "pt") return s!;
        if (map.TryGetValue(s!, out var t)) return Lang == "en" ? t.en : t.es;

        // "… N" e "… N (sem seguir)": traduz o texto e mantém o número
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
        // avisos na tela
        ["MiniWin pausado"] = ("MiniWin paused", "MiniWin en pausa"),
        ["MiniWin ativo"] = ("MiniWin active", "MiniWin activo"),
        ["Área total: ligada"] = ("Full area: on", "Área total: activada"),
        ["Área total: desligada"] = ("Full area: off", "Área total: desactivada"),
        ["Config recarregada"] = ("Config reloaded", "Configuración recargada"),
        ["Largura salva"] = ("Width saved", "Ancho guardado"),
        // menu da bandeja / botão direito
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
        // lista de atalhos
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
        // mensagens
        ["config.json inválido, usando padrão."] = ("Invalid config.json, using the defaults.", "config.json no válido; se usan los valores predeterminados."),
        ["Outra versão do MiniWin está rodando e não fechou. Feche-a pelo Gerenciador de Tarefas e abra esta de novo."] =
            ("Another version of MiniWin is running and did not close. End it in Task Manager and open this one again.",
             "Otra versión de MiniWin está en ejecución y no se cerró. Ciérrala desde el Administrador de tareas y abre esta de nuevo."),
        // rótulos do menu de atalhos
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
        // descrições (lista completa em "Atalhos…")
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
        // descrições com direção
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
