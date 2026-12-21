namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    // One action as reported by the Unreal plugin ("list" command).
    internal sealed class UnrealAction
    {
        [JsonPropertyName("id")]
        public String Id { get; set; }

        [JsonPropertyName("name")]
        public String Name { get; set; }

        [JsonPropertyName("group")]
        public String Group { get; set; }

        [JsonPropertyName("description")]
        public String Description { get; set; }

        [JsonPropertyName("icon")]
        public String Icon { get; set; }

        public Boolean SameAs(UnrealAction other) =>
            other != null && this.Id == other.Id && this.Name == other.Name && this.Group == other.Group
            && this.Description == other.Description && this.Icon == other.Icon;
    }
}
