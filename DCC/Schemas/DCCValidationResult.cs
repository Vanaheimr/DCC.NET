namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>
    /// Represents the outcome of validating an XML document against the PTB Digital Calibration Certificate (DCC) XSD schema.
    /// </summary>
    public sealed class DCCValidationResult
    {
        /// <summary>
        /// Gets a value indicating whether the XML document passed XSD validation without errors.
        /// </summary>
        public Boolean IsValid
            => Errors.Count == 0;

        /// <summary>
        /// Gets the validation errors reported during schema validation.
        /// </summary>
        public IReadOnlyList<String> Errors { get; }

        /// <summary>
        /// Gets the validation warnings reported during schema validation.
        /// </summary>
        public IReadOnlyList<String> Warnings { get; }

        /// <summary>
        /// Creates a new <see cref="DCCValidationResult"/>.
        /// </summary>
        /// <param name="errors">Validation error messages.</param>
        /// <param name="warnings">Validation warning messages.</param>
        public DCCValidationResult(IEnumerable<String> errors,
                                   IEnumerable<String> warnings)
        {
            ArgumentNullException.ThrowIfNull(errors);
            ArgumentNullException.ThrowIfNull(warnings);

            Errors   = [.. errors];
            Warnings = [.. warnings];
        }
    }

}
