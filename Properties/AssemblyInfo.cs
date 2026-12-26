using System.Runtime.CompilerServices;
using System.Windows;

// Permite que o projeto de testes acesse sobrecargas internas sem expor ganchos de teste na API pública
[assembly: InternalsVisibleTo("QuickTV.Tests")]

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,
    ResourceDictionaryLocation.SourceAssembly
)]
