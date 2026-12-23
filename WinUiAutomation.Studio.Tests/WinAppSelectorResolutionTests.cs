using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinUiAutomation.Studio;

namespace WinUiAutomation.Studio.Tests;

[TestClass]
public sealed class WinAppSelectorResolutionTests
{
    [TestMethod]
    [DataRow("unique")]
    [DataRow("scoped")]
    [DataRow("filtered")]
    [DataRow("hidden")]
    [DataRow("offscreen-root")]
    [DataRow("offscreen-duplicate")]
    [DataRow("unknown-visibility")]
    [DataRow("missing")]
    [DataRow("duplicate")]
    [DataRow("truncated")]
    [DataRow("failure")]
    public void GeneratedRootHelpersPreserveValidationWithBoundedProbes(string scenario)
    {
        string generated = WinAppCodeGenerator.Generate([CreateTask()]);
        int start = generated.IndexOf("function Test-WinAppField", StringComparison.Ordinal);
        int end = generated.IndexOf("# Resolve the recorded ancestor", start, StringComparison.Ordinal);
        Assert.IsTrue(start >= 0 && end > start);
        string helpers = generated[start..end];
        RunPowerShell("$scenario = '" + scenario + "'\n" + helpers + "\n" + """
            $ErrorActionPreference = 'Stop'
            Set-StrictMode -Version Latest
            $script:calls = [Collections.Generic.List[object]]::new()
            $script:responses = [Collections.Generic.List[string]]::new()
            function Add-Response([bool] $More, [object[]] $Matches) {
                $script:responses.Add((@{hasMore=$More; matches=@($Matches)} | ConvertTo-Json -Depth 5 -Compress))
            }
            function New-Match([string] $Id, [string] $Selector, [bool] $Hidden = $false) {
                return @{automationId=$Id; name=''; className=''; isOffscreen=$Hidden; selector=$Selector}
            }
            function winapp {
                $script:calls.Add(@($args))
                $global:LASTEXITCODE = if ($scenario -eq 'failure') { 1 } else { 0 }
                return $script:responses[$script:calls.Count - 1]
            }
            $ancestors = @([pscustomobject]@{automationId='leaf-root';name='';className='';type='Group'})
            $expectedCalls = 1
            $expectedSelector = 'live-root'
            $expectFailure = $false
            switch ($scenario) {
                'unique' { Add-Response $false @((New-Match 'leaf-root' 'live-root')) }
                'scoped' {
                    $ancestors += [pscustomobject]@{automationId='parent-root';name='';className='';type='Group'}
                    Add-Response $true @((New-Match 'leaf-root' 'duplicate-1'), (New-Match 'leaf-root' 'duplicate-2'))
                    Add-Response $false @((New-Match 'parent-root' 'live-parent'))
                    Add-Response $false @((New-Match 'leaf-root' 'live-root'))
                    $expectedCalls = 3
                }
                'filtered' {
                    $ancestors[0].automationId = 'contains:desired'
                    Add-Response $true @((New-Match 'other-1' 'other-1'), (New-Match 'other-2' 'other-2'))
                    Add-Response $false @((New-Match 'other-1' 'other-1'), (New-Match 'desired-id' 'live-root'))
                    $expectedCalls = 2
                }
                'hidden' { Add-Response $false @((New-Match 'leaf-root' 'hidden-root' $true), (New-Match 'leaf-root' 'live-root')) }
                'offscreen-root' { Add-Response $false @((New-Match 'leaf-root' 'live-root' $true)) }
                'offscreen-duplicate' {
                    Add-Response $false @((New-Match 'leaf-root' 'hidden-1' $true), (New-Match 'leaf-root' 'hidden-2' $true))
                    $expectFailure = $true
                }
                'unknown-visibility' {
                    Add-Response $false @(@{automationId='leaf-root'; name=''; className=''; selector='unknown-root'})
                    $expectFailure = $true
                }
                'missing' { Add-Response $false @(); $expectFailure = $true }
                'duplicate' {
                    Add-Response $false @((New-Match 'leaf-root' 'duplicate-1'), (New-Match 'leaf-root' 'duplicate-2'))
                    $expectFailure = $true
                }
                'truncated' {
                    Add-Response $true @((New-Match 'leaf-root' 'live-root'))
                    Add-Response $true @((New-Match 'leaf-root' 'live-root'))
                    $expectedCalls = 2
                    $expectFailure = $true
                }
                'failure' { Add-Response $false @(); $expectFailure = $true }
            }
            $failed = $false
            $windowTarget = if ($scenario -eq 'scoped') { @('-w', '1234') } else { @() }
            try { $selector = Resolve-WinAppRoot $ancestors 'test-app' 1 $windowTarget }
            catch {
                $failed = $true
                if (-not $expectFailure) { throw }
                if ($_.Exception.Message -notlike '*task 1*') { throw }
            }
            if ($failed -ne $expectFailure) { throw 'Incorrect failure behavior' }
            if (-not $failed -and $selector -ne $expectedSelector) { throw 'Incorrect selector' }
            if ($script:calls.Count -ne $expectedCalls) { throw "Unexpected call count: $($script:calls.Count)" }
            foreach ($call in $script:calls) {
                $limit = $call[[Array]::IndexOf($call, '--max') + 1]
                if ($limit -ne 2 -and $limit -ne 1000) { throw 'Unexpected search limit' }
            }
            if ($script:calls[0][[Array]::IndexOf($script:calls[0], '--max') + 1] -ne 2) { throw 'First probe was not bounded' }
            if ($scenario -eq 'scoped') {
                foreach ($call in $script:calls) {
                    if ($call -notcontains '-w' -or $call -contains '-a' -or $call[[Array]::IndexOf($call, '-w') + 1] -ne '1234') { throw 'Recursive search lost explicit window' }
                }
                $last = $script:calls[2]
                if ($last[[Array]::IndexOf($last, '--root') + 1] -ne 'live-parent') { throw 'Missing parent scope' }
                if (@($script:calls | Where-Object { $_ -contains 1000 }).Count -ne 0) { throw 'Expanded before narrowing' }
            }
            if ($scenario -in @('filtered', 'truncated')) {
                $last = $script:calls[1]
                if ($last[[Array]::IndexOf($last, '--max') + 1] -ne 1000) { throw 'Missing full-filter expansion' }
            }
            """ );
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(true, true, false)]
    [DataRow(false, false, true)]
    public void GeneratedClassOnlyActionProbesBeforeExpanding(bool truncated, bool multipleWindows, bool legacySelector)
    {
        string generated = WinAppCodeGenerator.Generate([CreateTask()]);
        RunPowerShell("$truncated = $" + truncated.ToString().ToLowerInvariant() + "\n" +
            "$multipleWindows = $" + multipleWindows.ToString().ToLowerInvariant() + "\n" +
            "$legacySelector = $" + legacySelector.ToString().ToLowerInvariant() + "\n" + """
            $script:searches = 0
            $script:actions = 0
            $script:discoveries = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') {
                    $script:discoveries++
                    if ($multipleWindows) { return '[{"hwnd":1234},{"hwnd":5678}]' }
                    return '[{"hwnd":1234}]'
                }
                if ($multipleWindows) {
                    if ($args -notcontains '-a' -or $args -contains '-w') { throw 'Lost app-wide targeting' }
                } else {
                    if ($args -notcontains '-w' -or $args -contains '-a') { throw 'Window was not pinned' }
                    if ($args[[Array]::IndexOf($args, '-w') + 1] -ne '1234') { throw 'Incorrect HWND' }
                }
                if ($args[1] -eq 'search') {
                    $script:searches++
                    $limit = $args[[Array]::IndexOf($args, '--max') + 1]
                    if ($limit -ne 2 -and $limit -ne 1000) { throw 'Unexpected search limit' }
                    $isLeaf = $args -contains 'LeafClass'
                    if ($isLeaf -and ($args -notcontains '--root' -or $args[[Array]::IndexOf($args, '--root') + 1] -ne 'live-root')) { throw 'Leaf search lost recorded scope' }
                    $more = $isLeaf -and $truncated -and $limit -eq 2
                    $leafSelector = if ($legacySelector) { 'legacy-leaf' } else { 'grp-1234' }
                    $match = @{name='';className='LeafClass';automationId='';isOffscreen=$false;selector=$leafSelector}
                    if (-not $isLeaf) { $match = @{name='';className='';automationId='recorded-root';isOffscreen=$false;selector='live-root'} }
                    return (@{hasMore=$more;matches=@($match)} | ConvertTo-Json -Depth 5 -Compress)
                }
                $expectedSelector = if ($legacySelector) { 'legacy-leaf' } else { 'grp-1234' }
                if ($args[1] -ne 'click' -or $args[2] -ne $expectedSelector -or $args -contains '--at') { throw 'Unexpected action' }
                if (($args -contains '--root') -ne ($multipleWindows -or $legacySelector)) { throw 'Incorrect action root scope' }
                if ($args -notcontains 'LeafClass' -or $args -notcontains 'Group') { throw 'Lost action predicates' }
                $script:actions++
            }
            """ + "\n& {\n" + generated + "\n}\n" + """
            if ($script:searches -ne (2 + [int]$truncated)) { throw "Unexpected searches: $script:searches" }
            if ($script:actions -ne 1) { throw 'Missing action' }
            if ($script:discoveries -ne 1) { throw 'Window discovery was repeated' }
            """ );
    }

    [TestMethod]
    [DataRow("unique")]
    [DataRow("multiple")]
    [DataRow("missing")]
    [DataRow("invalid")]
    [DataRow("absent-handle")]
    [DataRow("failure")]
    public void WindowDiscoveryPinsOnlyOneValidWindow(string scenario)
    {
        string generated = WinAppCodeGenerator.Generate([CreateTask()]);
        int start = generated.IndexOf("function Resolve-WinAppWindow", StringComparison.Ordinal);
        int end = generated.IndexOf("# Task 1:", start, StringComparison.Ordinal);
        RunPowerShell("$scenario = '" + scenario + "'\n" + generated[start..end] + "\n" + """
            $ErrorActionPreference = 'Stop'
            Set-StrictMode -Version Latest
            function winapp {
                $global:LASTEXITCODE = if ($scenario -eq 'failure') { 1 } else { 0 }
                switch ($scenario) {
                    'unique' { return '[{"hwnd":1234}]' }
                    'multiple' { return '[{"hwnd":1234},{"hwnd":5678}]' }
                    'missing' { return '[]' }
                    'invalid' { return '[{"hwnd":0}]' }
                    'absent-handle' { return '[{}]' }
                    'failure' { return '{"error":"discovery failed"}' }
                }
            }
            $expectedFailure = $scenario -notin @('unique', 'multiple')
            $failed = $false
            try { $options = @(Resolve-WinAppWindow 'test-app' 1) }
            catch {
                $failed = $true
                if (-not $expectedFailure -or $_.Exception.Message -notlike '*task 1*') { throw }
            }
            if ($failed -ne $expectedFailure) { throw 'Incorrect discovery failure behavior' }
            if (-not $failed) {
                $expected = if ($scenario -eq 'unique') { @('-w', '1234') } else { @('-a', 'test-app') }
                if (($options -join '|') -ne ($expected -join '|')) { throw 'Incorrect window selection' }
            }
            """);
    }

    [TestMethod]
    [DataRow("unique")]
    [DataRow("multiple")]
    [DataRow("missing")]
    [DataRow("invalid")]
    [DataRow("absent-handle")]
    [DataRow("absent-class")]
    [DataRow("wrong-case")]
    [DataRow("failure")]
    [DataRow("override")]
    [DataRow("no-identity")]
    [DataRow("whitespace-override")]
    public void UnnamedWindowDiscoveryRequiresOneExactClassMatch(string scenario)
    {
        string generated = WinAppCodeGenerator.Generate([CreateTask()]);
        int start = generated.IndexOf("function Resolve-WinAppWindow", StringComparison.Ordinal);
        int end = generated.IndexOf("# Task 1:", start, StringComparison.Ordinal);
        RunPowerShell("$scenario = '" + scenario + "'\n" + generated[start..end] + "\n" + """
            $ErrorActionPreference = 'Stop'
            Set-StrictMode -Version Latest
            $script:calls = 0
            function winapp {
                $script:calls++
                if ($args -notcontains '--json') { throw 'Window discovery arguments were split into characters' }
                if ($scenario -eq 'override') {
                    if ($args -notcontains '-a' -or $args[[Array]::IndexOf($args, '-a') + 1] -ne 'override-app') { throw 'Lost explicit app override' }
                } elseif ($args -contains '-a') { throw 'Passed empty app to winapp' }
                $global:LASTEXITCODE = if ($scenario -eq 'failure') { 1 } else { 0 }
                switch ($scenario) {
                    'unique' { return '[{"hwnd":5678,"className":"OtherWindow"},{"hwnd":1234,"className":"XamlExplorerHostIslandWindow"},{}]' }
                    'multiple' { return '[{"hwnd":1234,"className":"XamlExplorerHostIslandWindow"},{"hwnd":5678,"className":"XamlExplorerHostIslandWindow"}]' }
                    'missing' { return '[]' }
                    'invalid' { return '[{"hwnd":0,"className":"XamlExplorerHostIslandWindow"}]' }
                    'absent-handle' { return '[{"className":"XamlExplorerHostIslandWindow"}]' }
                    'absent-class' { return '[{"hwnd":1234}]' }
                    'wrong-case' { return '[{"hwnd":1234,"className":"xamlexplorerhostislandwindow"}]' }
                    'failure' { return '{"error":"discovery failed"}' }
                    'override' { return '[{"hwnd":1234,"className":"DifferentClass"}]' }
                    default { throw 'Discovery should not be called without usable identity' }
                }
            }
            $app = if ($scenario -eq 'override') { 'override-app' } elseif ($scenario -eq 'whitespace-override') { ' ' } else { '' }
            $class = if ($scenario -eq 'no-identity') { '' } else { 'XamlExplorerHostIslandWindow' }
            $expectedFailure = $scenario -notin @('unique', 'override')
            $failed = $false
            try { $options = @(Resolve-WinAppWindow $app 2 $class) }
            catch {
                $failed = $true
                if (-not $expectedFailure -or $_.Exception.Message -notlike '*task 2*') { throw }
                if ($scenario -in @('multiple', 'missing', 'absent-class', 'wrong-case') -and $_.Exception.Message -notlike '*XamlExplorerHostIslandWindow*') { throw }
            }
            if ($failed -ne $expectedFailure) { throw 'Incorrect unnamed discovery failure behavior' }
            if (-not $failed -and ($options -join '|') -ne '-w|1234') { throw 'Incorrect unnamed window selection' }
            $expectedCalls = if ($scenario -in @('no-identity', 'whitespace-override')) { 0 } else { 1 }
            if ($script:calls -ne $expectedCalls) { throw 'Unexpected window discovery count' }
            """);
    }

    [TestMethod]
    public void MixedNamedAndUnnamedTasksDiscoverTheirOwnWindowsWithoutAppOverride()
    {
        var window = new UiTreeNode(null) { Tag = "Window", ClassName = "XamlExplorerHostIslandWindow" };
        var root = new UiTreeNode(window) { Tag = "Pane", Name = "DesktopWindowXamlSource", ClassName = "Windows.UI.Composition.DesktopWindowContentBridge" };
        var leaf = new UiTreeNode(root) { Tag = "Pane", ClassName = "Windows.UI.Input.InputSite.WindowClass" };
        string generated = WinAppCodeGenerator.Generate([CreateTask(), new RecordedUiTask([window, root, leaf], EnumUiTaskName.LeftClick)]);
        StringAssert.Contains(generated, "Resolve-WinAppWindow $targetApp 2 'XamlExplorerHostIslandWindow'");
        RunPowerShell("""
            $script:discoveries = 0
            $script:actions = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') {
                    $script:discoveries++
                    if ($args -contains '-a') {
                        if ($args[[Array]::IndexOf($args, '-a') + 1] -ne 'Test App') { throw 'Unexpected named app' }
                        return '[{"hwnd":1234}]'
                    }
                    return '[{"hwnd":4321,"className":"XamlExplorerHostIslandWindow"},{"hwnd":1234,"className":"OtherWindow"}]'
                }
                if ($args -contains '-a' -or $args -notcontains '-w') { throw 'Lost explicit per-task window' }
                $handle = $args[[Array]::IndexOf($args, '-w') + 1]
                if ($handle -notin @('1234', '4321')) { throw 'Unexpected window handle' }
                if ($args[1] -eq 'search') {
                    $isLeaf = $args -contains '--root'
                    if ($handle -eq '1234') {
                        $match = if ($isLeaf) { @{name='';className='LeafClass';automationId='';isOffscreen=$false;selector='grp-1234'} } else { @{name='';className='';automationId='recorded-root';isOffscreen=$false;selector='grp-4567'} }
                    } else {
                        $match = if ($isLeaf) { @{name='';className='Windows.UI.Input.InputSite.WindowClass';automationId='';isOffscreen=$false;selector='pn-1234'} } else { @{name='DesktopWindowXamlSource';className='Windows.UI.Composition.DesktopWindowContentBridge';automationId='';isOffscreen=$false;selector='pn-4567'} }
                    }
                    return (@{hasMore=$false;matches=@($match)} | ConvertTo-Json -Depth 5 -Compress)
                }
                if ($args[1] -ne 'click' -or $args -contains '--at') { throw 'Unexpected action' }
                $expectedHandle = if ($script:actions -eq 0) { '1234' } else { '4321' }
                $expectedSelector = if ($script:actions -eq 0) { 'grp-1234' } else { 'pn-1234' }
                if ($handle -ne $expectedHandle -or $args[2] -ne $expectedSelector) { throw 'Action used the wrong task window' }
                $script:actions++
            }
            """ + "\n& {\n" + generated + "\n}\n" + """
            if ($script:discoveries -ne 2 -or $script:actions -ne 2) { throw 'Mixed-window recording did not complete' }
            """);
    }

    [TestMethod]
    public void ExactAutomationIdActionsRetainTheirRoot()
    {
        var window = new UiTreeNode(null) { Tag = "Window", Name = "Test App" };
        var root = new UiTreeNode(window) { Tag = "Group", AutomationId = "recorded-root" };
        var leaf = new UiTreeNode(root) { Tag = "Group", ClassName = "LeafClass", AutomationId = "leaf-id" };
        var task = new RecordedUiTask([window, root, leaf], EnumUiTaskName.LeftClick);
        string generated = WinAppCodeGenerator.Generate([task]);
        StringAssert.Contains(generated, "click 'leaf-id' --type 'Group' --class-name 'LeafClass' --root $targetRoot @targetWindow");
        Assert.IsFalse(generated.Contains("$targetActionOptions", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RightClicksUseLiveDocumentBoundsAndRecordedOffset(bool patternedTarget)
    {
        var window = new UiTreeNode(null) { Tag = "Window", Name = "Test App" };
        var root = new UiTreeNode(window) { Tag = "Group", AutomationId = "recorded-root" };
        var document = new UiTreeNode(root) { Tag = "Document", AutomationId = patternedTarget ? "" : "UniqueMessageBody_1", Name = patternedTarget ? "contains:Message body" : "" };
        var task = new RecordedUiTask([window, root, document], EnumUiTaskName.RightClick) { LeftLocal = 139, TopLocal = 89 };
        string original = task.GetJson();
        string generated = WinAppCodeGenerator.Generate([task]);
        Assert.AreEqual(original, task.GetJson());
        RunPowerShell("$patternedTarget = $" + patternedTarget.ToString().ToLowerInvariant() + "\n" + """
            $script:lookups = 0
            $script:clicks = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') { return '[{"hwnd":1234}]' }
                if ($args -notcontains '-w' -or $args[[Array]::IndexOf($args, '-w') + 1] -ne '1234') { throw 'Lost task window' }
                if ($args[1] -eq 'search') {
                    if ($args -contains 'recorded-root') { return '{"hasMore":false,"matches":[{"selector":"grp-root-abcd","isOffscreen":false,"automationId":"recorded-root"}]}' }
                    if (-not $patternedTarget -or $args -notcontains '--root' -or $args -notcontains 'Document') { throw 'Incorrect document search' }
                    return '{"hasMore":false,"matches":[{"selector":"doc-message-abcd","name":"Message body","isOffscreen":false}]}'
                }
                if ($args[1] -eq 'get-property') {
                    $expectedSelector = if ($patternedTarget) { 'doc-message-abcd' } else { 'UniqueMessageBody_1' }
                    if ($args[2] -ne $expectedSelector -or $args -notcontains 'Document' -or $args -notcontains 'BoundingRectangle') { throw 'Lost document identity' }
                    if (-not $patternedTarget -and $args -notcontains '--root') { throw 'Lost recorded document root' }
                    $script:lookups++
                    return '{"element":{"x":1807,"y":314,"width":572,"height":1038}}'
                }
                if ($args[1] -ne 'click' -or $args -notcontains '--right' -or $args -notcontains '--at' -or $args[[Array]::IndexOf($args, '--at') + 1] -ne '1946,403') { throw 'Right-click missed the recorded text location' }
                if ($args -contains '--root' -or $args -contains '--type' -or $args -contains '--class-name') { throw 'Invalid coordinate click predicates' }
                $script:clicks++
            }
            """ + "\n& {\n" + generated + "\n}\n" + """
            if ($script:lookups -ne 1 -or $script:clicks -ne 1) { throw 'Right-click did not complete' }
            """);
    }

    [TestMethod]
    [DataRow("lookup-failure")]
    [DataRow("empty-bounds")]
    [DataRow("outside-x")]
    [DataRow("outside-y")]
    [DataRow("negative-offset")]
    [DataRow("click-failure")]
    public void RightClicksStopOnInvalidLookupBoundsOrInput(string scenario)
    {
        var window = new UiTreeNode(null) { Tag = "Window", Name = "Test App" };
        var document = new UiTreeNode(window) { Tag = "Document", AutomationId = "UniqueMessageBody_1" };
        var task = new RecordedUiTask([window, document], EnumUiTaskName.RightClick) { LeftLocal = scenario == "negative-offset" ? -1 : 139, TopLocal = 89 };
        string generated = WinAppCodeGenerator.Generate([task]);
        RunPowerShell("$scenario = '" + scenario + "'\n" + """
            $script:clicks = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') { return '[{"hwnd":1234}]' }
                if ($args[1] -eq 'get-property') {
                    if ($scenario -eq 'lookup-failure') { $global:LASTEXITCODE = 1; return '{}' }
                    $width = if ($scenario -eq 'empty-bounds') { 0 } elseif ($scenario -eq 'outside-x') { 139 } else { 572 }
                    $height = if ($scenario -eq 'outside-y') { 89 } else { 1038 }
                    return (@{element=@{x=1807;y=314;width=$width;height=$height}} | ConvertTo-Json -Compress)
                }
                if ($args[1] -ne 'click' -or $scenario -ne 'click-failure') { throw 'Clicked after invalid lookup or bounds' }
                $script:clicks++
                $global:LASTEXITCODE = 1
            }
            $failed = $false
            try {
            """ + "\n& {\n" + generated + "\n}\n" + """
            } catch {
                $failed = $true
                $expected = if ($scenario -in @('lookup-failure', 'click-failure')) { '*failed at task 1*' } elseif ($scenario -eq 'empty-bounds') { '*no usable bounding rectangle*' } else { '*offset is outside*' }
                if ($_.Exception.Message -notlike $expected) { throw }
            }
            if (-not $failed) { throw 'Invalid right-click succeeded' }
            if ($script:clicks -ne [int]($scenario -eq 'click-failure')) { throw 'Incorrect click count' }
            """);
    }

    [TestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, true, true)]
    public void FirefoxMenuWrapperClicksUseLiveParentBoundsAndRecordedOffset(bool removeName, bool removeClass, bool removeId)
    {
        var task = CreateFirefoxMenuTask();
        string original = task.GetJson();
        if (removeId)
        {
            Assert.ThrowsExactly<NotSupportedException>(() => WinAppCodeGenerator.Generate([task], removeName, removeClass, removeId));
            Assert.AreEqual(original, task.GetJson());
            return;
        }
        string generated = WinAppCodeGenerator.Generate([task], removeName, removeClass, removeId);
        Assert.AreEqual(original, task.GetJson());
        Assert.IsFalse(generated.Contains("--class-name 'MozillaDropShadowWindowClass'", StringComparison.Ordinal));
        Assert.IsFalse(generated.Contains("--root", StringComparison.Ordinal));
        RunPowerShell("""
            $script:lookups = 0
            $script:clicks = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') { return '[{"hwnd":1234}]' }
                if ($args -contains '--root' -or $args -contains 'MozillaDropShadowWindowClass') { throw 'Targeted native wrapper' }
                if ($args -notcontains '-w' -or $args[[Array]::IndexOf($args, '-w') + 1] -ne '1234') { throw 'Lost task window' }
                if ($args[1] -eq 'search') {
                    throw 'Unnecessary selector search'
                }
                if ($args[1] -eq 'get-property') {
                    if ($args[2] -ne 'contentAreaContextMenu' -or $args -notcontains 'Menu') { throw 'Lost menu identity' }
                    $script:lookups++
                    return '{"element":{"x":500,"y":300,"width":275,"height":431}}'
                }
                if ($args[1] -ne 'click' -or $args -notcontains '--at' -or $args[[Array]::IndexOf($args, '--at') + 1] -ne '524,320') { throw 'Incorrect menu item point' }
                if ($args -contains '--type' -or $args -contains '--class-name') { throw 'Invalid coordinate click predicates' }
                $script:clicks++
            }
            """ + "\n& {\n" + generated + "\n}\n" + """
            if ($script:lookups -ne 1 -or $script:clicks -ne 1) { throw 'Menu click did not complete' }
            """);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("ambiguous")]
    [DataRow("empty-bounds")]
    [DataRow("outside-x")]
    [DataRow("outside-y")]
    [DataRow("negative-offset")]
    [DataRow("click-failure")]
    public void FirefoxMenuClicksStopOnInvalidLookupBoundsOrInput(string scenario)
    {
        var task = CreateFirefoxMenuTask();
        if (scenario == "negative-offset") task.LeftLocal = -1;
        string generated = WinAppCodeGenerator.Generate([task]);
        RunPowerShell("$scenario = '" + scenario + "'\n" + """
            $script:clicks = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') { return '[{"hwnd":1234}]' }
                if ($args[1] -eq 'get-property') {
                    if ($scenario -in @('missing', 'ambiguous')) { $global:LASTEXITCODE = 1; return '{}' }
                    $width = if ($scenario -eq 'empty-bounds') { 0 } elseif ($scenario -eq 'outside-x') { 24 } else { 275 }
                    $height = if ($scenario -eq 'outside-y') { 20 } else { 431 }
                    return (@{element=@{x=500;y=300;width=$width;height=$height}} | ConvertTo-Json -Compress)
                }
                if ($args[1] -ne 'click' -or $scenario -ne 'click-failure') { throw 'Clicked after invalid lookup or bounds' }
                $script:clicks++
                $global:LASTEXITCODE = 1
            }
            $failed = $false
            try {
            """ + "\n& {\n" + generated + "\n}\n" + """
            } catch {
                $failed = $true
                $expected = if ($scenario -in @('missing', 'ambiguous', 'click-failure')) { '*failed at task 1*' } elseif ($scenario -eq 'empty-bounds') { '*no usable bounding rectangle*' } else { '*offset is outside*' }
                if ($_.Exception.Message -notlike $expected) { throw }
            }
            if (-not $failed) { throw 'Invalid menu action succeeded' }
            if ($script:clicks -ne [int]($scenario -eq 'click-failure')) { throw 'Incorrect click count' }
            """);
    }

    [TestMethod]
    [DataRow(EnumUiTaskName.RightClick, " --right")]
    [DataRow(EnumUiTaskName.LeftDblClick, " --double")]
    public void FirefoxMenuClicksPreserveButtonOptions(EnumUiTaskName action, string option)
    {
        var task = CreateFirefoxMenuTask();
        task.UiTaskName = action;
        StringAssert.Contains(WinAppCodeGenerator.Generate([task]), "click --at $point @targetWindow" + option);
    }

    [TestMethod]
    [DataRow("different-id")]
    [DataRow("different-bounds")]
    [DataRow("different-window")]
    [DataRow("different-type")]
    public void UnrelatedMenuNodesKeepTheirRecordedClassFilter(string scenario)
    {
        var task = CreateFirefoxMenuTask(scenario);
        string generated = WinAppCodeGenerator.Generate([task]);
        StringAssert.Contains(generated, "--class-name 'MozillaDropShadowWindowClass'");
        Assert.IsFalse(generated.Contains("click --at", StringComparison.Ordinal));
    }

    private static RecordedUiTask CreateFirefoxMenuTask(string scenario = "")
    {
        var window = new UiTreeNode(null) { Tag = "Window", Name = "Test App", ClassName = scenario == "different-window" ? "OtherWindow" : "MozillaWindowClass" };
        var menu = new UiTreeNode(window) { Tag = "Menu", AutomationId = "contentAreaContextMenu", Left = "883", Top = "254", Width = "275", Height = "431" };
        var wrapper = new UiTreeNode(menu) { Tag = scenario == "different-type" ? "Pane" : "Menu", AutomationId = scenario == "different-id" ? "other-id" : "contentAreaContextMenu", ClassName = "MozillaDropShadowWindowClass", Left = scenario == "different-bounds" ? "884" : "883", Top = "254", Width = "275", Height = "431" };
        return new RecordedUiTask([window, menu, wrapper], EnumUiTaskName.LeftClick) { LeftLocal = 24, TopLocal = 20 };
    }

    [TestMethod]
    public void PopupRootCanBeOffscreenButResolvedActionMustBeVisible()
    {
        var window = new UiTreeNode(null) { Tag = "Window", Name = "PopupHost", ClassName = "Microsoft.UI.Content.PopupWindowSiteBridge" };
        var root = new UiTreeNode(window) { Tag = "Window", Name = "Popup", AutomationId = "OverflowPopup", ClassName = "Popup" };
        var leaf = new UiTreeNode(root) { Tag = "MenuItem", AutomationId = "properties", ClassName = "AppBarButton" };
        string generated = WinAppCodeGenerator.Generate([new RecordedUiTask([window, root, leaf], EnumUiTaskName.LeftClick)]);
        RunPowerShell("""
            $script:actions = 0
            function winapp {
                $global:LASTEXITCODE = 0
                if ($args[1] -eq 'list-windows') { return '[{"hwnd":1234}]' }
                if ($args[1] -eq 'search') {
                    if ($args -notcontains 'OverflowPopup' -or $args -notcontains '-w') { throw 'Lost structural root identity or window scope' }
                    return '{"hasMore":false,"matches":[{"name":"Popup","automationId":"OverflowPopup","className":"Popup","isOffscreen":true,"width":0,"height":0,"selector":"win-overflowpopup-1234"}]}'
                }
                if ($args[1] -ne 'click' -or $args[2] -ne 'properties' -or $args -notcontains '--root' -or $args[[Array]::IndexOf($args, '--root') + 1] -ne 'win-overflowpopup-1234') { throw 'Incorrect popup action or scope' }
                $script:actions++
            }
            """ + "\n& {\n" + generated + "\n}\n" + """
            if ($script:actions -ne 1) { throw 'Missing popup action' }
            """);

        int start = generated.IndexOf("function Test-WinAppField", StringComparison.Ordinal);
        int end = generated.IndexOf("# Resolve the recorded ancestor", start, StringComparison.Ordinal);
        RunPowerShell(generated[start..end] + "\n" + """
            $ErrorActionPreference = 'Stop'
            Set-StrictMode -Version Latest
            $json = '{"hasMore":false,"matches":[{"name":"Properties","automationId":"properties","className":"AppBarButton","isOffscreen":true,"selector":"hidden-item"}]}'
            $failed = $false
            try { Resolve-WinAppSelector $json 'Properties' 'AppBarButton' 2 'properties' }
            catch {
                $failed = $true
                if ($_.Exception.Message -notlike '*Task 2 requires one visible matching element; found 0*') { throw }
            }
            if (-not $failed) { throw 'Accepted an offscreen action target' }
            """);
    }

    private static RecordedUiTask CreateTask()
    {
        var window = new UiTreeNode(null) { Tag = "Window", Name = "Test App" };
        var root = new UiTreeNode(window) { Tag = "Group", AutomationId = "recorded-root" };
        var leaf = new UiTreeNode(root) { Tag = "Group", ClassName = "LeafClass" };
        return new RecordedUiTask([window, root, leaf], EnumUiTaskName.LeftClick);
    }

    [TestMethod]
    public void PowerShellHarnessProvidesAnIsolatedFailFastWinAppApplication()
    {
        RunPowerShell("""
            $ErrorActionPreference = 'Stop'
            $command = Get-Command winapp -CommandType Application -ErrorAction Stop
            if ($command.Path -ne (Join-Path $PSScriptRoot 'winapp.cmd')) { throw 'Resolved an installed winapp instead of the test stub' }
            & $command.Path
            if ($LASTEXITCODE -ne 99) { throw 'Unmocked winapp calls must fail' }
            """);
    }

    private static void RunPowerShell(string script)
    {
        string directory = Path.Combine(Path.GetTempPath(), "WinAppSelectorTest-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "test.ps1");
        string application = Path.Combine(directory, "winapp.cmd");
        Directory.CreateDirectory(directory);
        try
        {
            // Preserve the generated Application preflight; function mocks handle all UI commands.
            File.WriteAllText(application, "@echo off\r\nexit /b 99\r\n");
            File.WriteAllText(path, "$env:PATH = $PSScriptRoot\n" + script);
            var info = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", path })
                info.ArgumentList.Add(argument);
            using Process process = Process.Start(info)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail("PowerShell selector verification timed out.");
            }
            Assert.AreEqual(0, process.ExitCode, output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult());
        }
        finally
        {
            File.Delete(path);
            File.Delete(application);
            Directory.Delete(directory);
        }
    }
}
