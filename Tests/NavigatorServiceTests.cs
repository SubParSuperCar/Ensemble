using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EnsembleRoot.Tests;

public sealed class NavigatorServiceTests
{
	[Fact]
	public void GoBack_RecreatesPreviousPageSkippingExcluded()
	{
		var navigator = new NavigatorService(new ServiceCollection().BuildServiceProvider());

		navigator.GoTo<FirstPage>(arguments: "argument");
		var first = (FirstPage)navigator.Current!;

		navigator.GoTo<SecondPage>(true);
		navigator.GoTo<ThirdPage>();
		navigator.GoBack();

		Assert.True(first.WasDisposed);
		Assert.Equal("argument", Assert.IsType<FirstPage>(navigator.Current).Argument);
		Assert.NotSame(first, navigator.Current);
		Assert.False(navigator.CanGoBack);
	}

	public sealed class FirstPage(string argument) : ViewModelBase
	{
		public string Argument => argument;
		public bool WasDisposed => IsDisposed;
	}

	public sealed class SecondPage : ViewModelBase;

	public sealed class ThirdPage : ViewModelBase;
}
