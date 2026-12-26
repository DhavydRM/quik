using System;
using System.Collections.Generic;
using System.IO;
using QuickTV.Services;
using Xunit;

namespace QuickTV.Tests;

// Testes unitários (TDD - fase vermelha) para a futura classe QuickTV.Services.LCDeskService.
//
// Contrato esperado na implementação (expondo os ganchos de teste apenas via internal + InternalsVisibleTo):
//   - internal static string? FindLCDeskPath(
//         Func<string?> getRunningProcessPath,
//         Func<string, bool> fileExists,
//         Func<string?> findFromRegistry,
//         Func<string, string?> findPortableInFolder)
//     Observação: na busca real do Registro, percorrer subchaves de Uninstall por DisplayName ("LC Desk"),
//     pois a instalação MSI usa GUID ({08BDFB93-5389-4DE2-8D76-B9BD9C1875D9}) e DisplayIcon vazio.
//   - public static string BuildConnectionArguments(string? id, string? password = null)
public class LCDeskServiceTests
{
    private const string DefaultInstallExe = @"C:\Program Files\LCDesk\LCDesk.exe";
    private const string LcSistemasDir = @"C:\LC sistemas - Softhouse";

    // Garante que o processo do LC Desk já aberto tem prioridade sobre disco, Registro e portátil
    [Fact]
    public void FindLCDeskPath_WhenProcessIsRunning_ReturnsRunningPathWithoutCheckingDiskOrRegistry()
    {
        const string runningPath = @"D:\Custom\LCDesk\LCDesk.exe";
        bool fileExistsCalled = false;
        bool registryCalled = false;
        bool portableCalled = false;

        // Executa a busca simulando que o processo já está aberto
        string? result = LCDeskService.FindLCDeskPath(
            getRunningProcessPath: () => runningPath,
            fileExists: path =>
            {
                fileExistsCalled = true;
                return string.Equals(path, runningPath, StringComparison.OrdinalIgnoreCase);
            },
            findFromRegistry: () =>
            {
                registryCalled = true;
                return null;
            },
            findPortableInFolder: _ =>
            {
                portableCalled = true;
                return null;
            });

        Assert.Equal(runningPath, result);
        Assert.True(fileExistsCalled);
        Assert.False(registryCalled);
        Assert.False(portableCalled);
    }

    // Garante que um caminho vazio ou inexistente do processo cai para a busca nas pastas padrão
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FindLCDeskPath_WhenProcessPathIsEmpty_FallsBackToStandardInstallFolder(string? processPath)
    {
        List<string> checkedPaths = new();

        // Simula processo sem caminho válido, mas com LCDesk.exe instalado em Program Files
        string? result = LCDeskService.FindLCDeskPath(
            getRunningProcessPath: () => processPath,
            fileExists: path =>
            {
                checkedPaths.Add(path);
                return string.Equals(path, DefaultInstallExe, StringComparison.OrdinalIgnoreCase);
            },
            findFromRegistry: () => null,
            findPortableInFolder: _ => null);

        Assert.Equal(DefaultInstallExe, result);
        Assert.Contains(DefaultInstallExe, checkedPaths, StringComparer.OrdinalIgnoreCase);
    }

    // Garante que o Registro é consultado quando não há processo ativo nem instalação nas pastas padrão
    [Fact]
    public void FindLCDeskPath_WhenNotInStandardFolders_FallsBackToRegistry()
    {
        const string registryExe = @"E:\Apps\LCDesk\LCDesk.exe";
        bool registryCalled = false;
        bool portableCalled = false;

        // Simula pasta padrão ausente e retorno válido da consulta MSI no Registro
        string? result = LCDeskService.FindLCDeskPath(
            getRunningProcessPath: () => null,
            fileExists: path => string.Equals(path, registryExe, StringComparison.OrdinalIgnoreCase),
            findFromRegistry: () =>
            {
                registryCalled = true;
                return registryExe;
            },
            findPortableInFolder: _ =>
            {
                portableCalled = true;
                return null;
            });

        Assert.Equal(registryExe, result);
        Assert.True(registryCalled);
        Assert.False(portableCalled);
    }

    // Garante que a busca portátil percorre Downloads, Desktop e a pasta da LC Sistemas
    [Fact]
    public void FindLCDeskPath_WhenNotInstalled_SearchesPortableFoldersIncludingLcSistemas()
    {
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string downloads = Path.Combine(userProfile, "Downloads");
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string portableExe = Path.Combine(LcSistemasDir, "LCDesk (1).exe");
        List<string> searchedFolders = new();

        // Simula retorno vazio no processo, pastas padrão e Registro, achando portátil na LC Sistemas
        string? result = LCDeskService.FindLCDeskPath(
            getRunningProcessPath: () => null,
            fileExists: path => string.Equals(path, portableExe, StringComparison.OrdinalIgnoreCase),
            findFromRegistry: () => null,
            findPortableInFolder: folder =>
            {
                searchedFolders.Add(folder);
                return string.Equals(folder, LcSistemasDir, StringComparison.OrdinalIgnoreCase)
                    ? portableExe
                    : null;
            });

        Assert.Equal(portableExe, result);
        Assert.Contains(downloads, searchedFolders, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(desktop, searchedFolders, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(LcSistemasDir, searchedFolders, StringComparer.OrdinalIgnoreCase);
    }

    // Garante retorno null quando o LC Desk não é encontrado em nenhum dos locais previstos
    [Fact]
    public void FindLCDeskPath_WhenExecutableIsNotFoundAnywhere_ReturnsNull()
    {
        // Simula todas as etapas falhando
        string? result = LCDeskService.FindLCDeskPath(
            getRunningProcessPath: () => null,
            fileExists: _ => false,
            findFromRegistry: () => null,
            findPortableInFolder: _ => null);

        Assert.Null(result);
    }

    // Garante montagem correta dos argumentos --connect e --password com ID e senha válidos
    [Fact]
    public void BuildConnectionArguments_WithIdAndPassword_ReturnsConnectAndPasswordArguments()
    {
        string args = LCDeskService.BuildConnectionArguments("123456789", "suaSenha");

        Assert.Equal("--connect 123456789 --password \"suaSenha\"", args);
    }

    // Garante remoção de espaços, hífens e pontos do ID e espaços nas pontas da senha
    [Fact]
    public void BuildConnectionArguments_WithFormattedIdAndPaddedPassword_SanitizesBoth()
    {
        string args = LCDeskService.BuildConnectionArguments(" 123 456-789.0 ", "  minhaSenha  ");

        Assert.Equal("--connect 1234567890 --password \"minhaSenha\"", args);
    }

    // Garante que a flag --password não é incluída quando a senha está vazia ou nula
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildConnectionArguments_WithoutPassword_OmitsPasswordFlag(string? password)
    {
        string args = LCDeskService.BuildConnectionArguments("123456789", password);

        Assert.Equal("--connect 123456789", args);
    }

    // Garante retorno vazio quando o ID não possui dígitos úteis
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" - . ")]
    public void BuildConnectionArguments_WhenIdHasNoDigits_ReturnsEmptyString(string? invalidId)
    {
        string args = LCDeskService.BuildConnectionArguments(invalidId, "suaSenha");

        Assert.Equal(string.Empty, args);
    }

    // Garante escape de aspas duplas na senha para não quebrar a linha de comando do LCDesk.exe
    [Fact]
    public void BuildConnectionArguments_WhenPasswordContainsQuotes_EscapesQuotes()
    {
        string args = LCDeskService.BuildConnectionArguments("123456789", "se\"nha");

        Assert.Equal("--connect 123456789 --password \"se\\\"nha\"", args);
    }
}
