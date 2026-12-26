using System;
using System.Collections.Generic;
using System.Windows.Input;
using QuickTV.Services;

namespace QuickTV.Models;

// Representa uma combinação de teclas de atalho (modificadores + tecla virtual do Windows)
public class HotkeyBinding
{
    public uint Modifiers { get; set; }

    public uint VirtualKey { get; set; }

    // Construtor padrão necessário para carregar o JSON
    public HotkeyBinding()
    {
    }

    // Cria um atalho já removendo a flag interna MOD_NOREPEAT para facilitar comparações
    public HotkeyBinding(uint modifiers, uint virtualKey)
    {
        Modifiers = modifiers & ~HotkeyManager.MOD_NOREPEAT;
        VirtualKey = virtualKey;
    }

    // Cria uma cópia independente deste atalho
    public HotkeyBinding Clone()
    {
        return new HotkeyBinding(Modifiers, VirtualKey);
    }

    // Compara se dois atalhos usam exatamente os mesmos modificadores e a mesma tecla
    public bool Matches(HotkeyBinding? other)
    {
        // Se o outro atalho for nulo, não são iguais
        if (other == null)
        {
            return false;
        }

        uint cleanThis = Modifiers & ~HotkeyManager.MOD_NOREPEAT;
        uint cleanOther = other.Modifiers & ~HotkeyManager.MOD_NOREPEAT;
        return cleanThis == cleanOther && VirtualKey == other.VirtualKey;
    }

    // Converte o atalho para texto legível (ex.: "Ctrl+Shift+Q" ou "F8")
    public string ToDisplayString()
    {
        List<string> parts = new();

        // Adiciona cada modificador ativo na ordem padrão
        if ((Modifiers & HotkeyManager.MOD_CONTROL) != 0)
        {
            parts.Add("Ctrl");
        }
        if ((Modifiers & HotkeyManager.MOD_ALT) != 0)
        {
            parts.Add("Alt");
        }
        if ((Modifiers & HotkeyManager.MOD_SHIFT) != 0)
        {
            parts.Add("Shift");
        }

        parts.Add(FormatVirtualKey(VirtualKey));
        return string.Join("+", parts);
    }

    // Converte o código numérico da tecla do Windows em um nome amigável para exibir na tela
    private static string FormatVirtualKey(uint vk)
    {
        // Se for letra A–Z, devolve a própria letra maiúscula
        if (vk >= 0x41 && vk <= 0x5A)
        {
            return ((char)vk).ToString();
        }

        // Se for número 0–9 do topo do teclado, devolve o dígito
        if (vk >= 0x30 && vk <= 0x39)
        {
            return ((char)vk).ToString();
        }

        // Se for tecla de função F1–F12, devolve "F1" .. "F12"
        if (vk >= 0x70 && vk <= 0x7B)
        {
            return $"F{vk - 0x6F}";
        }

        // Para outras teclas especiais, tenta converter pelo enum Key do WPF
        Key wpfKey = KeyInterop.KeyFromVirtualKey((int)vk);
        if (wpfKey != Key.None)
        {
            return wpfKey.ToString();
        }

        return $"0x{vk:X2}";
    }
}

// Agrupa os atalhos configurados para TeamViewer, AnyDesk, LC Desk e cópia rápida de texto (OCR)
public class HotkeyConfig
{
    private const uint VK_A = 0x41;
    private const uint VK_C = 0x43;
    private const uint VK_Q = 0x51;
    private const uint VK_Z = 0x5A;

    public HotkeyBinding TeamViewer { get; set; } = CreateDefaultTeamViewer();

    public HotkeyBinding AnyDesk { get; set; } = CreateDefaultAnyDesk();

    public HotkeyBinding LCDesk { get; set; } = CreateDefaultLCDesk();

    public HotkeyBinding TextCopy { get; set; } = CreateDefaultTextCopy();

    // Retorna o atalho padrão do TeamViewer (Ctrl+Shift+Q)
    public static HotkeyBinding CreateDefaultTeamViewer()
    {
        return new HotkeyBinding(HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_Q);
    }

    // Retorna o atalho padrão do AnyDesk (Ctrl+Shift+A)
    public static HotkeyBinding CreateDefaultAnyDesk()
    {
        return new HotkeyBinding(HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_A);
    }

    // Retorna o atalho padrão do LC Desk (Ctrl+Shift+Z)
    public static HotkeyBinding CreateDefaultLCDesk()
    {
        return new HotkeyBinding(HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_Z);
    }

    // Retorna o atalho padrão de captura rápida de texto para o clipboard (Ctrl+Shift+C)
    public static HotkeyBinding CreateDefaultTextCopy()
    {
        return new HotkeyBinding(HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, VK_C);
    }

    // Cria uma configuração completa com os atalhos padrão do QUIK
    public static HotkeyConfig CreateDefault()
    {
        return new HotkeyConfig
        {
            TeamViewer = CreateDefaultTeamViewer(),
            AnyDesk = CreateDefaultAnyDesk(),
            LCDesk = CreateDefaultLCDesk(),
            TextCopy = CreateDefaultTextCopy()
        };
    }
}
