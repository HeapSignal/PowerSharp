# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes a PPTM and a PPT with every kind of module, two kinds of references and names outside of ASCII (T33.10.03). It needs "Trust access to the VBA project object model", which a
# person switches on; the script changes no setting. A locked project and signatures are made by hand (docs/dev/windows-tasks.md).
param($app, [string] $out)
$ErrorActionPreference = 'Stop'
$auml = [string][char]0xE4; $ouml = [string][char]0xF6; $szlig = [string][char]0xDF
$deck = $app.Presentations.Add(0)
$slide = $deck.Slides.Add(1, 11)
$slide.Shapes.Item(1).TextFrame.TextRange.Text = 'PowerSharp macro fixture'
$project = $deck.VBProject
$project.Name = 'PowerSharpFixture'
$module = $project.VBComponents.Add(1); $module.Name = 'Module1'
$module.CodeModule.AddFromString("Public Function Probe() As String`r`n    Probe = ""ran""`r`nEnd Function`r`nSub Start()`r`n    MsgBox ""Gr${ouml}${szlig}e""`r`nEnd Sub`r`n")
$module = $project.VBComponents.Add(1); $module.Name = "Z${auml}hler"
$module.CodeModule.AddFromString("Public Anzahl As Long`r`nSub Erh${auml}hen()`r`n    Anzahl = Anzahl + 1`r`nEnd Sub`r`n")
$module = $project.VBComponents.Add(2); $module.Name = 'Class1'
$module.CodeModule.AddFromString("Public Name As String`r`n")
$module = $project.VBComponents.Add(3); $module.Name = 'Form1'
$button = $module.Designer.Controls.Add('Forms.CommandButton.1'); $button.Caption = 'OK'
$module.CodeModule.AddFromString("Private Sub UserForm_Click()`r`n    Unload Me`r`nEnd Sub`r`n")
$null = $project.References.AddFromGuid('{420B2830-E718-11CF-893D-00A0C9054228}', 1, 0)   # Microsoft Scripting Runtime
$deck.RemovePersonalInformation = -1
$deck.SaveAs((Join-Path $out 'vba-all-modules.pptm'), 25)
$deck.SaveAs((Join-Path $out 'vba-all-modules.ppt'), 1)
$deck.Close()
# The same without the class of the slide and the form, for a small case.
$deck = $app.Presentations.Add(0)
$null = $deck.Slides.Add(1, 12)
$module = $deck.VBProject.VBComponents.Add(1); $module.Name = 'Module1'
$module.CodeModule.AddFromString("Public Function Probe() As String`r`n    Probe = ""ran""`r`nEnd Function`r`n")
$deck.RemovePersonalInformation = -1
$deck.SaveAs((Join-Path $out 'vba-one-module.pptm'), 25)
$deck.Close()
'3 files'
