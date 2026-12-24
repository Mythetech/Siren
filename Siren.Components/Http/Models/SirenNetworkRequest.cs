using System;
using Siren.Components.Http.Comparison;

namespace Siren.Components.Http.Models
{
    public class SirenNetworkRequest
    {
        public Guid Id { get; } = Guid.NewGuid();

        public HttpRequest? Request { get; set; }

        public RequestResult? Response { get; set; }

        /// <summary>
        /// What <see cref="Response"/> answered and when, if that is known.
        /// </summary>
        public ResponseOrigin? Origin { get; set; }

        public string? DisplayText { get; set; }

        /// <summary>
        /// The response that <see cref="Response"/> replaced.
        /// </summary>
        public ReceivedResponse? Previous { get; internal set; }

        /// <summary>
        /// The response chosen to compare each new one with. Null compares with <see cref="Previous"/>.
        /// </summary>
        public ReceivedResponse? Baseline { get; internal set; }

        public bool IsSending { get; internal set; }

        public SirenNetworkRequest Copy()
        {
            return new SirenNetworkRequest
            {
                Request = Request?.Copy(),
                Response = Response?.Copy(),
                Origin = Origin,
                DisplayText = DisplayText,
                Previous = Previous,
                Baseline = Baseline
            };
        }
    }
}

