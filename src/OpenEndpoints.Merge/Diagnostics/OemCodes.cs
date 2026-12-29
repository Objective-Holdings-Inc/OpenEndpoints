// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace OpenEndpoints.Merge.Diagnostics;

/// <summary>
/// Closed list of merge diagnostics. Plan aliases: MERGE0001 = <see cref="VersionFloor"/>,
/// MERGE0102 = <see cref="ComponentConflict"/>.
/// </summary>
public static class OemCodes
{
    public const string PathEscape = "OEM0001";
    public const string MissingFile = "OEM0002";
    public const string InvalidConfig = "OEM0003";
    public const string UnreadableFile = "OEM0004";
    public const string WriteFailed = "OEM0005";
    public const string VersionFloor = "OEM1001";
    public const string NoSources = "OEM1002";
    public const string UnreachableSource = "OEM1003";
    public const string InvalidJson = "OEM1004";
    public const string DuplicateJsonKey = "OEM1005";
    public const string PrototypePollutionKey = "OEM1006";
    public const string ExternalRef = "OEM1007";
    public const string DocumentTooLarge = "OEM1008";
    public const string NestingTooDeep = "OEM1009";
    public const string RefCycle = "OEM1010";
    public const string MissingRefTarget = "OEM1011";
    public const string UnknownKind = "OEM1012";
    public const string DuplicatePathMethod = "OEM1101";
    public const string ComponentConflict = "OEM1102";
    public const string SecuritySchemeConflict = "OEM1103";
    public const string OperationIdConflict = "OEM1104";
    public const string WebhookConflict = "OEM1105";
    public const string CatalogFormat = "OEM1106";
    public const string CatalogTypeConflict = "OEM1107";
    public const string CatalogServiceConflict = "OEM1108";
    public const string IdGrammar = "OEM1109";
    public const string EntityShapeConflict = "OEM1110";
    public const string AbsoluteServerKept = "OEM1112";
    public const string TagDescriptionMismatch = "OEM1113";
    public const string RootExtensionDropped = "OEM1114";
    public const string SourceServersDropped = "OEM1115";
    public const string RouteHintConflict = "OEM1116";
    public const string BakedLoopback = "OEM1117";
    public const string InvalidMount = "OEM1118";
    public const string DuplicateMount = "OEM1119";
    public const string InvalidCatalog = "OEM1120";
    public const string CatalogPathConflict = "OEM1122";
}
