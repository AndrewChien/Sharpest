// C# comparison host definition for the existing Sharpest receiver-effect attribute.
namespace Sharpest.CompilerServices;

[System.AttributeUsage(System.AttributeTargets.Method | System.AttributeTargets.Property)]
public sealed class ReadOnlyReceiverAttribute : System.Attribute { }
