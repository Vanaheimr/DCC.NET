namespace org.GraphDefined.Vanaheimr.DCC
{

    /// <summary>Outcome of a single verification step.</summary>
    public enum DCCCheckStatus : Byte
    {
        /// <summary>No conclusive check was performed.</summary>
        NotChecked,
        /// <summary>The check succeeded.</summary>
        Valid,
        /// <summary>The check failed.</summary>
        Invalid
    }

    /// <summary>Integrity of the signed content, independent of policy, trust and DCC validation.</summary>
    public enum DCCIntegrity : Byte
    {
        /// <summary>Verification could not be completed.</summary>
        NotChecked,
        /// <summary>A readable document contains no signatures.</summary>
#pragma warning disable CA1720 // Matches the DCC.TS integrity status "unsigned".
        Unsigned,
#pragma warning restore CA1720
        /// <summary>Every signature verified.</summary>
        Valid,
        /// <summary>At least one signature failed.</summary>
        Invalid
    }

    /// <summary>Origin of the keys that verified the entire document.</summary>
    public enum DCCKeyTrust : Byte
    {
        /// <summary>No complete verification.</summary>
        NotEstablished,
        /// <summary>Only embedded keys were used.</summary>
        Untrusted,
        /// <summary>All signatures verified with caller-supplied trusted keys.</summary>
        Trusted
    }

    /// <summary>Common XMLDSig and COSE verification evidence. No instrument decision is inferred.</summary>
    public abstract record DCCVerificationResult
    {
        internal DCCChecks Checks { get; init; } = new();

        /// <summary>Machine-readable resource limit diagnostic, if a check could not complete.</summary>
        public String? LimitCode => Checks.LimitCode;

        /// <summary>All requested checks succeeded. An embedded key can satisfy this compatibility verdict.</summary>
        public abstract Boolean AllValid { get; }

        /// <summary>Cryptographic integrity of all signatures.</summary>
        public DCCIntegrity Integrity => Checks.Integrity;

        /// <summary>Trust established independently of any embedded certificate or key identifier.</summary>
        public DCCKeyTrust KeyTrust => Checks.KeyTrust;

        /// <summary>All signatures verified with caller-trusted keys, even if a separate check failed.</summary>
        public Boolean Authenticated => KeyTrust == DCCKeyTrust.Trusted;

        /// <summary>Signature policy outcome, evaluated only after complete integrity verification.</summary>
        public DCCCheckStatus PolicyStatus => Checks.PolicyStatus;

        /// <summary>PTB schema diagnostics, if requested and available.</summary>
        public DCCValidationResult? Validation => Checks.Validation;

        /// <summary>Vanaheimr profile findings, if requested and the XSD succeeded.</summary>
        public DCCSchematronResult? Profile => Checks.Profile;

        /// <summary>PTB XSD status.</summary>
        public DCCCheckStatus Schema => Status(Validation?.IsValid);

        /// <summary>Semantic and metrological Schematron status.</summary>
        public DCCCheckStatus Schematron => Status(Profile?.IsValid);

        /// <summary>Valid only after both XSD and Schematron succeeded. An XSD failure is conclusive.</summary>
        public DCCCheckStatus DomainValidity => Schema == DCCCheckStatus.Invalid ? Schema : Schematron;

        /// <summary>Strict document acceptance requires authentication, policy and full domain validation.</summary>
        public Boolean Accepted => AllValid && Authenticated && PolicyStatus == DCCCheckStatus.Valid &&
                                   DomainValidity == DCCCheckStatus.Valid;

        private static DCCCheckStatus Status(Boolean? valid)
            => valid switch { true => DCCCheckStatus.Valid, false => DCCCheckStatus.Invalid, _ => DCCCheckStatus.NotChecked };
    }

    internal sealed record DCCChecks(DCCIntegrity         Integrity    = DCCIntegrity.NotChecked,
                                     DCCKeyTrust          KeyTrust     = DCCKeyTrust.NotEstablished,
                                     DCCCheckStatus       PolicyStatus = DCCCheckStatus.NotChecked,
                                     DCCValidationResult? Validation   = null,
                                     DCCSchematronResult? Profile      = null,
                                     String?              LimitCode    = null)
    {
        internal static DCCChecks Evaluate(IEnumerable<(DCCCheckStatus Status, DCCSignatureFamily Family)> signatures,
                                           Boolean trusted, DCCSignaturePolicy policy, List<String> errors,
                                           DCCValidationResult? validation, Func<DCCSchematronResult>? validateProfile)
        {
            DCCSchematronResult? profile = null;
            String? limitCode = null;
            if (validation?.IsValid == true && validateProfile is not null)
            {
                try { profile = validateProfile(); }
                catch (DCCLimitException ex)
                {
                    limitCode = ex.Code;
                    errors.Add(ex.Message);
                }
            }
            if (validation is not null)
                errors.AddRange(validation.Errors);
            if (profile is not null)
                errors.AddRange(profile.Findings.Where(f => f.Role == "error").Select(f => $"{f.Id}: {f.Message}"));

            var entries = signatures.ToArray();
            var integrity = entries.Length == 0 ? DCCIntegrity.Unsigned :
                            entries.Any(s => s.Status == DCCCheckStatus.Invalid) ? DCCIntegrity.Invalid :
                            entries.All(s => s.Status == DCCCheckStatus.Valid) ? DCCIntegrity.Valid : DCCIntegrity.NotChecked;
            if (integrity != DCCIntegrity.Valid)
                return new(integrity, Validation: validation, Profile: profile, LimitCode: limitCode);

            var composite = entries.Any(s => s.Family == DCCSignatureFamily.HybridComposite);
            var pq        = entries.Any(s => s.Family == DCCSignatureFamily.PostQuantum);
            var satisfied = policy switch
            {
                DCCSignaturePolicy.RequireAllPresentValid => true,
                DCCSignaturePolicy.RequirePostQuantum     => composite || pq,
                DCCSignaturePolicy.RequireHybrid          => composite || (pq && entries.Any(s => s.Family == DCCSignatureFamily.Classical)),
                _                                         => false
            };
            if (!satisfied)
                errors.Add($"Signature policy {policy} failed.");

            return new(integrity, trusted ? DCCKeyTrust.Trusted : DCCKeyTrust.Untrusted,
                       satisfied ? DCCCheckStatus.Valid : DCCCheckStatus.Invalid, validation, profile, limitCode);
        }
    }

}
