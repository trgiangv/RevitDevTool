#if !REVIT2023_OR_GREATER
namespace RevitMcpToolSet.Utilities;

/// <summary>Gives Revit 2022 the string rules of later versions, which ignore case.</summary>
internal static class StringFilterRuleExtensions
{
    extension(ParameterFilterRuleFactory)
    {
        public static FilterRule CreateEqualsRule(ElementId parameter, string value) =>
            ParameterFilterRuleFactory.CreateEqualsRule(parameter, value, false);

        public static FilterRule CreateNotEqualsRule(ElementId parameter, string value) =>
            ParameterFilterRuleFactory.CreateNotEqualsRule(parameter, value, false);

        public static FilterRule CreateContainsRule(ElementId parameter, string value) =>
            ParameterFilterRuleFactory.CreateContainsRule(parameter, value, false);

        public static FilterRule CreateNotContainsRule(ElementId parameter, string value) =>
            ParameterFilterRuleFactory.CreateNotContainsRule(parameter, value, false);

        public static FilterRule CreateBeginsWithRule(ElementId parameter, string value) =>
            ParameterFilterRuleFactory.CreateBeginsWithRule(parameter, value, false);

        public static FilterRule CreateEndsWithRule(ElementId parameter, string value) =>
            ParameterFilterRuleFactory.CreateEndsWithRule(parameter, value, false);
    }
}
#endif
