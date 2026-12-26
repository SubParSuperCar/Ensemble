using System.Diagnostics.CodeAnalysis;
using EnsembleRoot.Ui.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace EnsembleRoot.Ui.Extensions;

public static class ServiceProviderExtensions
{
	private const DynamicallyAccessedMemberTypes Constructors = DynamicallyAccessedMemberTypes.PublicConstructors;

	/// <summary>
	///     Creates a view model with its dependencies injected but untracked by the container, which would otherwise
	///     hold every disposable transient until its scope ends. Its owner alone disposes it. The arguments go to the
	///     constructor parameters of their types.
	/// </summary>
	public static TViewModel Create<[DynamicallyAccessedMembers(Constructors)] TViewModel>(
		this IServiceProvider services, params object[] arguments) where TViewModel : ViewModelBase =>
		ActivatorUtilities.CreateInstance<TViewModel>(services, arguments);
}
