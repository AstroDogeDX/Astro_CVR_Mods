# Run with PowerShell 7 after a local Release build.
$ErrorActionPreference = 'Stop'
$dll = [Reflection.Assembly]::LoadFile((Resolve-Path "$PSScriptRoot/bin/Release/SwiftKeys.dll").Path)
function Assert-Equal($actual, $expected) {
    if ($actual -cne $expected) { throw "Expected [$expected], got [$actual]" }
}
function Invoke-Internal($target, $method, [object[]]$arguments) {
    $target.GetType().GetMethod($method, 36).Invoke($target, $arguments)
}
function New-Editor([string]$value, [int]$limit, [bool]$multi) {
    $type = $dll.GetType('Astro.SwiftKeys.Editor')
    $type.GetConstructors(36)[0].Invoke(@($value,$limit,$multi))
}
function Get-Draft($editor) { Invoke-Internal $editor get_Value @() }
$layout = $dll.GetType('Astro.SwiftKeys.Layout')
$placement = [Activator]::CreateInstance($dll.GetType('Astro.SwiftKeys.Placement'),$true)
$corner = $placement.GetType().GetMethod('Corner',40)
$gesture = $placement.GetType().GetMethod('Gesture',40)
foreach ($i in 0..3) {
    $x = if ($i -band 1) { 1180 } else { 20 }
    $y = if ($i -band 2) { 640 } else { 20 }
    Assert-Equal ($corner.Invoke($null,@([single]$x,[single]$y,660))) $i
    $stripY = if ($i -band 2) { 180 } else { 20 }
    Assert-Equal ($corner.Invoke($null,@([single]$x,[single]$stripY,200))) $i
    Assert-Equal ($gesture.Invoke($null,@($i,$true,$false,$false))) 'Resize'
    Assert-Equal ($gesture.Invoke($null,@($i,$false,$false,$false))) 'Resize'
    Assert-Equal ($gesture.Invoke($null,@($i,$false,$true,$true))) 'Resize'
}
foreach ($xy in @(@(10,330,4),@(1190,330,5),@(600,10,6),@(600,650,7))) {
    Assert-Equal ($corner.Invoke($null,@([single]$xy[0],[single]$xy[1],660))) $xy[2]
}
foreach ($xy in @(@(1110,29),@(75,600),@(1100,600),@(600,24),@(24,330),@(-1,0))) {
    Assert-Equal ($corner.Invoke($null,@([single]$xy[0],[single]$xy[1],660))) -1
}
Assert-Equal ($gesture.Invoke($null,@(-1,$true,$false,$false))) 'Move'
Assert-Equal ($gesture.Invoke($null,@(-1,$false,$true,$true))) 'Move'
Assert-Equal ($gesture.Invoke($null,@(-1,$false,$false,$true))) $null
Assert-Equal ($gesture.Invoke($null,@(-1,$false,$true,$false))) $null
function Assert-Near([double]$actual,[double]$expected) {
    Assert-Equal ([Math]::Abs($actual-$expected) -lt 0.0001) $true
}
$desktopHeight = $placement.GetType().GetMethod('DesktopHeight',40)
$desktopCenter = $placement.GetType().GetMethod('DesktopCenter',40)
foreach ($aspect in (1631/917),(4/3),(21/9),(9/16)) {
    foreach ($full in $false,$true) {
        $height = if ($full) { 660 } else { 200 }
        $limit = if ($full) { 0.41 } else { 0.105 }
        $fraction = $desktopHeight.Invoke($null,@([single]$aspect,$full))
        Assert-Near $fraction ([Math]::Min($limit,0.86*$aspect*$height/1200/1.45))
        Assert-Near ($desktopCenter.Invoke($null,@($fraction,$false))-$fraction/2) 0.02
        Assert-Near ($desktopCenter.Invoke($null,@($fraction,$true))+$fraction/2) 0.98
    }
}
$fade = $placement.GetType().GetMethod('Fade',40)
foreach ($t in -1,0,0.25,0.5,0.75,1,2) {
    $x = [Math]::Clamp([double]$t,0.0,1.0)
    Assert-Near ($fade.Invoke($null,@([single]$t))) ($x*$x*(3-2*$x))
}
foreach ($height in 200,660) {
    Invoke-Internal $placement Set @([single]0,[single]0.1,[single]1.25)
    foreach ($row in -1,0,29,91,160,200,201,330,659) {
        $y = [single](0.1 + ($row-$height/2)*1.25/660)
        Assert-Near (Invoke-Internal $placement PanelY @($y,$height)) $row
    }
}
foreach ($scale in [single]1, [single]1.45) {
    foreach ($size in [single]0.5, [single]1, [single]2) {
        Invoke-Internal $placement Set @([single]0.4,[single]-0.3,$size)
        foreach ($fraction in -0.01,0,0.04,0.5,0.94,1,1.01) {
            $x = [single](0.4 + ($fraction - 0.5) * $scale * $size)
            $y = [single](-0.3 + ($fraction - 0.5) * $size)
            Assert-Near (Invoke-Internal $placement LocalX @($x,$scale)) $fraction
            Assert-Near (Invoke-Internal $placement LocalY @($y)) $fraction
        }
    }
}
# A tilted title bar has a different depth from the panel center. Moving
# across the desktop should keep that same grabbed point under the cursor.
Invoke-Internal $placement Set @([single]0,[single]0,[single]1.2)
foreach ($depth in 0.7,1.0,1.6) {
    Invoke-Internal $placement SetDepth @([single]$depth)
    foreach ($x in -0.7,0,0.6) {
        foreach ($y in -0.4,0,0.35) {
            $z = 1.5*$depth-0.06
            $dx = (0.31+1.2*$x)/$z
            $dy = (0.22-0.65*$y)/$z
            Invoke-Internal $placement Slide @([single]-0.31,[single]-0.22,[single](-$z),[single]$dx,[single]$dy,[single]1,[single]1.2,[single]0.65)
            Assert-Near (Invoke-Internal $placement get_X @()) $x
            Assert-Near (Invoke-Internal $placement get_Y @()) $y
            Assert-Near (Invoke-Internal $placement get_Size @()) 1.2
            Assert-Near (Invoke-Internal $placement get_Depth @()) $depth
        }
    }
}
Invoke-Internal $placement SetDepth @([single]1)
$distance = $placement.GetType().GetMethod('RayDistance',40)
Assert-Near ($distance.Invoke($null,@([single]0,[single]0,[single]4))) 2
Assert-Near ($distance.Invoke($null,@([single]0,[single]9,[single]4))) -1
# Construct a point on a known, tilted keyboard. Aim a ray from a hand
# offset from the eye and recover the keyboard pose from the grab point.
foreach ($yaw in -0.85,0,0.7) {
    foreach ($pitch in -0.42,0,0.36) {
        foreach ($grab in @(@(0,0),@(-0.53,-0.3),@(0.45,0.34))) {
            $gx,$gy = $grab
            $w = 1.2
            $h = 0.65
            $radius = 1.25
            $right = $gx*$w
            $up = -$gy*$h
            $forward = $radius*[Math]::Cos($pitch) + $up*[Math]::Sin($pitch)
            $x = $forward*[Math]::Sin($yaw) + $right*[Math]::Cos($yaw)
            $y = $up*[Math]::Cos($pitch) - $radius*[Math]::Sin($pitch)
            $z = $forward*[Math]::Cos($yaw) - $right*[Math]::Sin($yaw)
            $dx = $x-0.2
            $dy = $y+0.25
            $dz = $z-0.3
            $length = [Math]::Sqrt($dx*$dx+$dy*$dy+$dz*$dz)
            $along = (0.2*$dx-0.25*$dy+0.3*$dz)/$length
            $r2 = $radius*$radius+$right*$right+$up*$up
            Assert-Near ($distance.Invoke($null,@([single]$along,[single]0.1925,[single]$r2))) $length
            Invoke-Internal $placement Set @([single]0,[single]0,[single]1)
            Invoke-Internal $placement Begin @([single]$gx,[single]$gy)
            Invoke-Internal $placement MoveTo @([single]$x,[single]$y,[single]$z,[single]$w,[single]$h,[single]$radius)
            Assert-Near (Invoke-Internal $placement Yaw @([single]$w,[single]$radius)) $yaw
            Assert-Near (Invoke-Internal $placement Pitch @([single]$h,[single]$radius)) $pitch
        }
    }
}
Invoke-Internal $placement Set @([single]0.75,[single]0.2,[single]1)
Assert-Equal ((Invoke-Internal $placement LocalX @([single]0,[single]1)) -lt 0) $true
Invoke-Internal $placement Begin @([single]0.5,[single]-0.2)
Invoke-Internal $placement Resize @([single]0.375,[single]-0.4)
Assert-Near (Invoke-Internal $placement get_Size @()) 1.5
Invoke-Internal $placement Resize @([single]0.75,[single]0.2)
Assert-Near (Invoke-Internal $placement get_Size @()) 0.5
Invoke-Internal $placement Resize @([single]-2,[single]-2)
Assert-Near (Invoke-Internal $placement get_Size @()) 2
$roll = $placement.GetType().GetMethod('FollowRoll',40)
foreach ($angle in 0,15,16,90,180,344,345,359) {
    Assert-Equal ($roll.Invoke($null,@([single]$angle,[single]15))) ($angle -gt 15 -and $angle -lt 345)
}
Invoke-Internal $placement Set @([single]0,[single]0,[single]1)
Invoke-Internal $placement Begin @([single]0.725,[single]0)
Invoke-Internal $placement Stretch @(5,[single]1.0875,[single]0.5)
Assert-Near (Invoke-Internal $placement get_Horizontal @()) 1.5
Assert-Near (Invoke-Internal $placement get_Vertical @()) 1
Invoke-Internal $placement Begin @([single]0,[single]-0.5)
Invoke-Internal $placement Stretch @(6,[single]0.4,[single]-0.4)
Assert-Near (Invoke-Internal $placement get_Vertical @()) 0.8
Assert-Near (Invoke-Internal $placement LocalX @([single]1.0875,[single]1.45)) 1
Assert-Near (Invoke-Internal $placement LocalY @([single]-0.4)) 0
Invoke-Internal $placement SetDepth @([single]0.1)
Assert-Near (Invoke-Internal $placement get_Depth @()) 0.4
Assert-Near (Invoke-Internal $placement get_Size @()) 1
Invoke-Internal $placement Begin @([single]1.0875,[single]0.4)
Invoke-Internal $placement Stretch @(3,[single]2.175,[single]0.8)
Assert-Near (Invoke-Internal $placement get_Size @()) 2
Assert-Near (Invoke-Internal $placement get_Horizontal @()) 1.5
Assert-Near (Invoke-Internal $placement get_Vertical @()) 0.8
$character = $layout.GetMethod('Character',40)
$normal = $layout.GetField('Normal',40).GetRawConstantValue()
$upper = $layout.GetField('Upper',40).GetRawConstantValue()
Assert-Equal $normal.Length $upper.Length
for ($i=0; $i -lt $normal.Length; $i++) {
    Assert-Equal ($character.Invoke($null,@([string]$normal[$i],$true,$false))) ([string]$upper[$i])
    Assert-Equal ($character.Invoke($null,@([string]$normal[$i],$false,$true))) ([string]$normal[$i])
}
Assert-Equal ($character.Invoke($null,@('a',$false,$true))) 'A'
Assert-Equal ($character.Invoke($null,@('a',$true,$true))) 'a'
$predictor = [Activator]::CreateInstance($dll.GetType('Astro.SwiftKeys.Predictor'), $true)
# A tap near a three-key junction can briefly visit two neighbors.
$pointerType = $dll.GetType('Astro.SwiftKeys.KeyPointer')
$left = [Activator]::CreateInstance($pointerType,$true)
$right = [Activator]::CreateInstance($pointerType,$true)
$edit = New-Editor '' 0 $false
$edit.GetType().GetField('AutoCapitalize',36).SetValue($edit,$false)
Invoke-Internal $edit TypeKey @('a',$false,$false)
Invoke-Internal $edit TapSpace @([single]1)
Invoke-Internal $edit TapSpace @([single]1.25)
Invoke-Internal $edit TypeKey @('b',$false,$false)
Invoke-Internal $edit TypeKey @('c',$true,$false)
Assert-Equal (Get-Draft $edit) 'a. bC'
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'ive',$false,$false)) $true
Assert-Equal (Get-Draft $edit) "a. bC i've "
Invoke-Internal $edit TapSpace @([single]2)
Invoke-Internal $edit TapSpace @([single]2.2)
Assert-Equal (Get-Draft $edit) "a. bC i've. "
foreach ($case in @(@('abc',0,1.5,'abc  '),@('abc',4,1.2,'abc '),@('abc!',0,1.2,'abc!  '))) {
    $edit = New-Editor '' $case[1] $false
    Invoke-Internal $edit Insert @($case[0])
    Invoke-Internal $edit TapSpace @([single]1)
    Invoke-Internal $edit TapSpace @([single]$case[2])
    Assert-Equal (Get-Draft $edit) $case[3]
}
$edit = New-Editor '' 0 $false
Invoke-Internal $edit Insert @('abc😀de')
Invoke-Internal $left Begin @('Space',[single]400,[single]600,(Invoke-Internal $edit Snapshot @()),$false)
Invoke-Internal $edit TapSpace @([single]1)
Assert-Equal (Invoke-Internal $left ScrubSpace @([single]335,$true,$false)) $null
Assert-Equal (Invoke-Internal $left ScrubSpace @([single]280,$false,$false)) $null
Assert-Equal (Invoke-Internal $left ScrubSpace @([single]300,$true,$true)) $null
$scrub = Invoke-Internal $left ScrubSpace @([single]322,$true,$false)
Assert-Equal (Invoke-Internal $scrub get_Caret @()) 6
Assert-Equal (Invoke-Internal $left ScrubSpace @([single]334,$true,$false)) $null
$scrub = Invoke-Internal $left ScrubSpace @([single]244,$true,$false)
Assert-Equal (Get-Draft $scrub) 'abc😀de'
Assert-Equal (Invoke-Internal $scrub get_Caret @()) 3
$scrub = Invoke-Internal $left ScrubSpace @([single]400,$true,$false)
Assert-Equal (Invoke-Internal $scrub get_Caret @()) 7
Assert-Equal (Invoke-Internal $left FinishSwipe @($predictor,$false)) $null
$draft = New-Editor '' 0 $false
Invoke-Internal $left Begin @('t',[single]400,[single]300,$draft,$false)
Invoke-Internal $left SmoothSwipe @([single]410,[single]290,[single]0.01,$false)
$sx = $pointerType.GetField('SwipeX',36)
$sy = $pointerType.GetField('SwipeY',36)
Assert-Equal ($sx.GetValue($left) -gt 400 -and $sx.GetValue($left) -lt 405) $true
Assert-Equal ($sy.GetValue($left) -lt 300 -and $sy.GetValue($left) -gt 295) $true
Invoke-Internal $left SmoothSwipe @([single]700,[single]300,[single]0.01,$false)
Assert-Equal ($sx.GetValue($left) -gt 685) $true
Invoke-Internal $left SmoothSwipe @([single]710,[single]305,[single]0.01,$true)
Assert-Near ($sx.GetValue($left)) 710
Assert-Near ($sy.GetValue($left)) 305
Invoke-Internal $left Begin @('t',[single]400,[single]300,$draft,$false)
Assert-Equal (Invoke-Internal $left Track @([single]410,[single]300,'y')) $false
Assert-Equal (Invoke-Internal $left Track @([single]414,[single]316,'g')) $false
Assert-Equal (Invoke-Internal $left Track @([single]446,[single]300,'y')) $false
Assert-Equal (Invoke-Internal $left FinishSwipe @($predictor,$false)) $null
Invoke-Internal $left Begin @('t',[single]400,[single]300,$draft,$false)
Assert-Equal (Invoke-Internal $left Track @([single]447,[single]300,'y')) $false
Assert-Equal (Invoke-Internal $left Track @([single]477,[single]300,'y')) $false
Assert-Equal (Invoke-Internal $left Track @([single]400,[single]389,'g')) $false
Assert-Equal (Invoke-Internal $left Track @([single]450,[single]350,'g')) $false
Assert-Equal (Invoke-Internal $left Track @([single]478,[single]300,'y')) $true
Assert-Equal (Invoke-Internal $left FinishSwipe @($predictor,$false)) $null
Invoke-Internal $left Begin @('t',[single]400,[single]300,$draft,$false)
Assert-Equal (Invoke-Internal $left Track @([single]400,[single]390,'g')) $true
Assert-Equal (Invoke-Internal $left FinishSwipe @($predictor,$false)) $null
Invoke-Internal $left Begin @('y',[single]500,[single]300,$draft,$false)
Assert-Equal (Invoke-Internal $left Track @([single]734,[single]300,'o')) $true
Assert-Equal (Invoke-Internal $left Track @([single]578,[single]300,'u')) $true
Assert-Equal (Get-Draft (Invoke-Internal $left FinishSwipe @($predictor,$false))) 'you '

# Interleave two tap lifetimes. A late release must never replace newer input.
foreach ($reverse in $false,$true) {
    $draft = New-Editor '' 0 $false
    $before = Invoke-Internal $draft Snapshot @()
    Invoke-Internal $draft Insert @('y')
    Invoke-Internal $left Begin @('y',[single]500,[single]300,$before,$false)
    Assert-Equal (Invoke-Internal $left Track @([single]734,[single]300,'o')) $true
    Assert-Equal (Invoke-Internal $left Track @([single]578,[single]300,'u')) $true
    Invoke-Internal $left CancelPrediction @()
    Invoke-Internal $draft Insert @('a')
    Invoke-Internal $right Begin @('a',[single]200,[single]400,$null,$false)
    Assert-Equal ($pointerType.GetField('Held',36).GetValue($left)) 'y'
    Assert-Equal ($pointerType.GetField('Held',36).GetValue($right)) 'a'
    $first,$second = if ($reverse) { $right,$left } else { $left,$right }
    Assert-Equal (Invoke-Internal $first FinishSwipe @($predictor,$false)) $null
    Assert-Equal ($null -ne $pointerType.GetField('Held',36).GetValue($second)) $true
    Assert-Equal (Invoke-Internal $second FinishSwipe @($predictor,$false)) $null
    Assert-Equal (Get-Draft $draft) 'ya'
}
Assert-Equal (@(Invoke-Internal $predictor Suggest @('how '))[0]) 'are'
Assert-Equal (@(Invoke-Internal $predictor Suggest @('say Hell')) -ccontains 'Hello') $true
Assert-Equal (@(Invoke-Internal $predictor Suggest @('chilloutv'))[0]) 'chilloutvr'
foreach ($word in "you've","don't","you're","I've","can't","that's","isn't","we've","she's","he's","who's") {
    $trace = $word.Replace("'","").ToLowerInvariant()
    $results = @(Invoke-Internal $predictor Swipe @($trace))
    Assert-Equal $results[0] $word
    Assert-Equal ($results -contains $trace) ($trace -eq 'cant')
    Assert-Equal (@(Invoke-Internal $predictor Suggest @($trace))[0]) $word
}
foreach ($word in 'well',"we'll") {
    Assert-Equal (@(Invoke-Internal $predictor Swipe @('wel')) -ccontains $word) $true
}
foreach ($prefix in 'You','Youv','Youve',"You'v","You'") {
    $edit = New-Editor '' 0 $false
    Invoke-Internal $edit Insert @("say " + $prefix)
    Invoke-Internal $edit Predict @($predictor)
    $choices = $edit.GetType().GetField('Choices',36).GetValue($edit)
    $index = [array]::IndexOf($choices,"You've")
    Assert-Equal ($index -ge 0) $true
    Invoke-Internal $edit Choose @($index)
    Assert-Equal (Get-Draft $edit) "say You've "
}
$edit = New-Editor '' 0 $false
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'youve',$true,$false)) $true
Assert-Equal (Get-Draft $edit) "You've "
Assert-Equal (Invoke-Internal $edit get_UnderlineLength @()) 6
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) ''
foreach ($word in 'world','test','quick','swipe','hello') {
    Assert-Equal (@(Invoke-Internal $predictor Swipe @($word))[0]) $word
}
$edit = New-Editor 'replace me' 20 $false
Invoke-Internal $edit Insert @('say')
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hgfertyuioplo',$true,$false)) $true
Assert-Equal (Get-Draft $edit) 'say Hello '
Invoke-Internal $edit TypeKey @(' ',$false,$false)
Assert-Equal (Get-Draft $edit) 'say Hello '
Invoke-Internal $edit Insert @('chilloutv')
Invoke-Internal $edit Predict @($predictor)
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'say Hello chilloutvr'
$edit = New-Editor "a`r`nb" 4 $false
Assert-Equal (Get-Draft $edit) 'a b'
Invoke-Internal $edit Insert @('ab😃z')
Assert-Equal (Get-Draft $edit) 'ab😃'
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'ab'
Invoke-Internal $edit Move @(-1,$false)
Invoke-Internal $edit Insert @('x')
Assert-Equal (Get-Draft $edit) 'axb'
$edit = New-Editor "a`r`nb" 0 $true
Assert-Equal (Get-Draft $edit) "a`nb"
$edit = New-Editor 'ok' 2 $false
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$false,$false)) $false
Assert-Equal (Get-Draft $edit) 'ok'
$edit = New-Editor 'original' 0 $false
$snapshot = Invoke-Internal $edit Snapshot @()
Invoke-Internal $edit Insert @('h')
Assert-Equal (Get-Draft $edit) 'h'
Assert-Equal (Invoke-Internal $snapshot Swipe @($predictor,'helo',$false,$false)) $true
Assert-Equal (Get-Draft $snapshot) 'hello '
foreach ($case in @(
    @{trace='you'; winner='You'; other='Toy'},
    @{trace='toy'; winner='Toy'; other='You'},
    @{trace='yuioiu'; winner='You'; other='Toy'},
    @{trace='tyuioiuy'; winner='Toy'; other='You'}
)) {
    $edit = New-Editor '' 0 $false
    Invoke-Internal $edit Insert @('say')
    Assert-Equal (Invoke-Internal $edit Swipe @($predictor,$case.trace,$true,$false)) $true
    Assert-Equal (Get-Draft $edit) ('say ' + $case.winner + ' ')
    $choices = $edit.GetType().GetField('Choices',36).GetValue($edit)
    Assert-Equal $choices[0] $case.other
    Assert-Equal ($choices -ccontains $case.winner) $false
    Assert-Equal ($choices.Length -le 3) $true
    Invoke-Internal $edit Choose @(0)
    Assert-Equal (Get-Draft $edit) ('say ' + $case.other + ' ')
}
$edit = New-Editor '' 0 $false
Invoke-Internal $edit Insert @('say later')
foreach ($i in 1..6) { Invoke-Internal $edit Move @(-1,$false) }
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'toy',$true,$true)) $true
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'say YOU later'
Assert-Equal (Invoke-Internal $edit get_UnderlineStart @()) 4
Assert-Equal (Invoke-Internal $edit get_UnderlineLength @()) 3
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'say later'
Assert-Equal (Invoke-Internal $edit get_Caret @()) 3

# A swipe owns only its own automatically inserted whitespace.
foreach ($prefix in 'say','say ','') {
    $edit = New-Editor '' 0 $false
    Invoke-Internal $edit Insert @($prefix)
    Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$false,$false)) $true
    Assert-Equal (Invoke-Internal $edit get_UnderlineLength @()) 5
    Invoke-Internal $edit Move @(-1,$true)
    Assert-Equal (Get-Draft $edit) $prefix
    Assert-Equal (Invoke-Internal $edit get_UnderlineLength @()) 0
}
$edit = New-Editor '' 0 $false
Invoke-Internal $edit Insert @('say')
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'toy',$false,$false)) $true
Invoke-Internal $edit Choose @(0)
Invoke-Internal $edit Predict @($predictor)
Assert-Equal (Get-Draft $edit) 'say you '
Assert-Equal (Invoke-Internal $edit get_UnderlineLength @()) 3
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'say'
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'sa'

$edit = New-Editor '' 0 $false
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$false,$false)) $true
Invoke-Internal $edit TypeKey @('!',$false,$false)
Assert-Equal (Get-Draft $edit) 'hello!'
Invoke-Internal $edit Move @(-1,$true)
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'hell'
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'world',$false,$false)) $true
Invoke-Internal $edit Move @(-1,$false)
Invoke-Internal $edit Move @(1,$false)
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'hell world'

# A little over one key to start, then 1.25 keys per additional word.
$edit = New-Editor '' 0 $false
Invoke-Internal $edit Insert @("one don't 😃")
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'world',$false,$false)) $true
$initial = Get-Draft $edit
$drag = $dll.GetType('Astro.SwiftKeys.BackspaceDrag').GetConstructors(36)[0].Invoke(@($edit,[single]1000))
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Invoke-Internal $drag Update @([single]975)) $null
Assert-Equal (Invoke-Internal $drag Update @([single]922)) $null
Assert-Equal (Invoke-Internal $drag get_PauseRepeat @()) $true
Assert-Equal (Invoke-Internal $drag get_Active @()) $false
Assert-Equal (Get-Draft (Invoke-Internal $drag Update @([single]917))) "one don't 😃"
Assert-Equal (Invoke-Internal $drag Update @([single]820)) $null
Assert-Equal (Get-Draft (Invoke-Internal $drag Update @([single]819))) "one don't"
# Small reversals near a threshold should neither restore nor delete a word.
Assert-Equal (Invoke-Internal $drag Update @([single]830)) $null
Assert-Equal (Invoke-Internal $drag Update @([single]818)) $null
Assert-Equal (Invoke-Internal $drag Update @([single]723)) $null
Assert-Equal (Get-Draft (Invoke-Internal $drag Update @([single]722))) 'one'
Assert-Equal (Get-Draft (Invoke-Internal $drag Update @([single]800))) "one don't"
$restored = Invoke-Internal $drag Update @([single]1000)
Assert-Equal (Get-Draft $restored) $initial
Assert-Equal (Invoke-Internal $restored get_UnderlineLength @()) 5
Assert-Equal (Get-Draft (Invoke-Internal $drag Update @([single]0))) ''
$edit = New-Editor '' 0 $true
Invoke-Internal $edit Insert @("first`nsecond third! later")
foreach ($i in 1..6) { Invoke-Internal $edit Move @(-1,$false) }
Invoke-Internal $edit DeleteWords @(2)
Assert-Equal (Get-Draft $edit) "first`n later"
$edit = New-Editor '' 0 $true
foreach ($c in "hi. there! how? yes.`nnext".ToCharArray()) {
    Invoke-Internal $edit TypeKey @([string]$c,$false,$false)
}
Assert-Equal (Get-Draft $edit) "Hi. There! How? Yes.`nNext"
$edit = New-Editor 'replaced' 0 $false
Invoke-Internal $edit TypeKey @('a',$true,$false)
Assert-Equal (Get-Draft $edit) 'a'
Invoke-Internal $edit Insert @('. ')
Invoke-Internal $edit Predict @($predictor)
Assert-Equal ($edit.GetType().GetField('Choices',36).GetValue($edit)[1]) 'You'
$upperCase = Invoke-Internal $edit Uppercase @($false,$false)
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$upperCase,$false)) $true
Invoke-Internal $edit TypeKey @('w',$false,$false)
Assert-Equal (Get-Draft $edit) 'a. Hello w'
$edit = New-Editor '' 0 $false
foreach ($word in 'hello','world') {
    $upperCase = Invoke-Internal $edit Uppercase @($false,$false)
    Assert-Equal (Invoke-Internal $edit Swipe @($predictor,$word,$upperCase,$false)) $true
}
Assert-Equal (Get-Draft $edit) 'Hello world '
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'Hello '
$edit = New-Editor '' 5 $false
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$true,$false)) $true
Assert-Equal (Get-Draft $edit) 'Hello'
Invoke-Internal $edit TypeKey @('.',$false,$false)
Assert-Equal (Get-Draft $edit) 'Hello'
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) ''
$edit = New-Editor '' 6 $false
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$true,$false)) $true
Invoke-Internal $edit TypeKey @(']',$false,$false)
Assert-Equal (Get-Draft $edit) 'Hello]'
$edit = New-Editor '' 0 $false
Invoke-Internal $edit Insert @('Hello ')
Invoke-Internal $edit TypeKey @('.',$false,$false)
Assert-Equal (Get-Draft $edit) 'Hello .'
$hint = $layout.GetMethod('SymbolHint',40)
foreach ($id in 'a','Shift','Back','Space','Preview') {
    Assert-Equal ($hint.Invoke($null,@($id,$false))) $null
}
$swiped = New-Editor '' 0 $false
Assert-Equal (Invoke-Internal $swiped Swipe @($predictor,'hello',$true,$false)) $true
foreach ($baseKey in $normal.ToCharArray()) {
    $edit = Invoke-Internal $swiped Snapshot @()
    $key = [string]$baseKey
    $expected = [string]$upper[$normal.IndexOf($baseKey)]
    Assert-Equal ($hint.Invoke($null,@($key,$false))) $expected
    Assert-Equal ($hint.Invoke($null,@($key,$true))) $null
    Assert-Equal ($character.Invoke($null,@($key,$true,$false))) $expected
    Assert-Equal ($hint.Invoke($null,@($key,$false))) $expected
    Invoke-Internal $left Begin @($key,[single]100,[single]50,(Invoke-Internal $edit Snapshot @()),$false)
    Invoke-Internal $edit TypeKey @($key,$false,$false)
    $prefix = if ([char]::IsDigit($baseKey)) { 'Hello ' } else { 'Hello' }
    Assert-Equal (Get-Draft $edit) ($prefix + $key)
    Assert-Equal (Invoke-Internal $left FlickSymbol @([single]100,[single]85)) $null
    Assert-Equal (Invoke-Internal $left FlickSymbol @([single]200,[single]110)) $null
    Assert-Equal (Invoke-Internal $left Track @([single]100,[single]130,'q')) $false
    $symbol = Invoke-Internal $left FlickSymbol @([single]111,[single]120)
    Assert-Equal (Get-Draft $symbol) ('Hello' + $expected)
    Assert-Equal (Invoke-Internal $left FlickSymbol @([single]111,[single]150)) $null
}
Invoke-Internal $left Begin @('1',[single]100,[single]50,$edit,$false)
Invoke-Internal $left CancelPrediction @()
Assert-Equal (Invoke-Internal $left FlickSymbol @([single]100,[single]140)) $null
# Selection works in either direction and only the selected range is edited.
foreach ($range in @(@(4,7),@(7,4))) {
    foreach ($dir in -1,1) {
        $edit = New-Editor 'one two three' 0 $false
        Invoke-Internal $edit Select $range
        Assert-Equal (Invoke-Internal $edit get_CopyText @()) 'two'
        $arrow = Invoke-Internal $edit Snapshot @()
        Invoke-Internal $arrow Move @($dir,$false)
        Assert-Equal (Invoke-Internal $arrow get_Caret @()) $(if ($dir -lt 0) {4} else {7})
        Invoke-Internal $edit Move @($dir,$true)
        Assert-Equal (Get-Draft $edit) 'one  three'
        Assert-Equal (Invoke-Internal $edit get_Caret @()) 4
        Assert-Equal (Invoke-Internal $edit get_Selected @()) $false
    }
    $edit = New-Editor 'one two three' 13 $false
    Invoke-Internal $edit Select $range
    Invoke-Internal $edit Insert @('four')
    Assert-Equal (Get-Draft $edit) 'one fou three'
    Invoke-Internal $edit Select $range
    Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'toy',$false,$false)) $true
    Assert-Equal (Get-Draft $edit) 'one toy three'
}
$edit = New-Editor 'abde' 0 $false
Invoke-Internal $edit Select @(2,2)
Invoke-Internal $edit TypeKey @('c',$false,$false)
Assert-Equal (Get-Draft $edit) 'abcde'
Assert-Equal (Invoke-Internal $edit get_CopyText @()) 'abcde'
$preview = [Activator]::CreateInstance($dll.GetType('Astro.SwiftKeys.Preview'),$true)
$edit = New-Editor "Wi😃e`u{301}" 0 $false
$widths = [single[]]@(0,20,24,24,42,42,54)
$measure = [Func[string,single]]{param($s) $widths[$s.Length]}
$null = Invoke-Internal $preview Display @($edit,[single]100,$measure)
foreach ($case in @(@(-1,0),@(11,1),@(23,2),@(31,2),@(35,4),@(46,4),@(55,6))) {
    Assert-Equal (Invoke-Internal $preview Hit @([single]$case[0])) $case[1]
}
Assert-Near (Invoke-Internal $preview CursorX @(6)) 54
Assert-Near (Invoke-Internal $preview CaretGap @(6)) 2
Assert-Near (Invoke-Internal $preview CaretGap @(4)) 0
Invoke-Internal $edit Select @(6,2)
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Get-Draft $edit) 'Wi'
$edit = New-Editor ('x'*120) 0 $false
$measure = [Func[string,single]]{param($s) $s.Length*10}
$null = Invoke-Internal $preview Display @($edit,[single]640,$measure)
Assert-Equal (Invoke-Internal $preview get_End @()) 120
Assert-Equal (Invoke-Internal $preview Scroll @(-1)) 55
Invoke-Internal $edit Select @(100,55)
$null = Invoke-Internal $preview Display @($edit,[single]640,$measure)
Assert-Equal (Invoke-Internal $preview get_Start @()) 55
$measure = [Func[string,single]]{param($s) $s.Length*5 + ($s.Length-$s.Replace('W','').Length)*15}
$edit = New-Editor '' 0 $false
Invoke-Internal $edit Insert @(('i'*99)+' ')
Assert-Equal (Invoke-Internal $preview Display @($edit,[single]500,$measure)) (('i'*99)+' ')
Assert-Near (Invoke-Internal $preview CursorX @(100)) 500
Invoke-Internal $edit Insert @('W')
Assert-Equal (Invoke-Internal $preview Display @($edit,[single]500,$measure)) (('i'*95)+' W')
Assert-Near (Invoke-Internal $preview CursorX @(100)) 480
Assert-Equal (Invoke-Internal $preview Hit @([single]491)) 101
Invoke-Internal $edit Move @(-1,$true)
Assert-Equal (Invoke-Internal $preview Display @($edit,[single]500,$measure)) (('i'*99)+' ')
$edit = New-Editor ('W'*40) 0 $false
Assert-Equal (Invoke-Internal $preview Display @($edit,[single]500,$measure)) ('W'*25)
Assert-Equal (Invoke-Internal $preview get_Start @()) 15
$units = [Func[string,single]]{param($s) [Globalization.StringInfo]::ParseCombiningCharacters($s).Length*10}
$edit = New-Editor "x😃e`u{301}z" 0 $false
Assert-Equal (Invoke-Internal $preview Display @($edit,[single]30,$units)) "😃e`u{301}z"
Assert-Equal (Invoke-Internal $preview get_Start @()) 1
# Text Comms uses an in-memory stand-in for the native send callback.
$history = [Activator]::CreateInstance($dll.GetType('Astro.SwiftKeys.CommsHistory'),$true)
$sent = [Collections.Generic.List[string]]::new()
$send = [Action[string]]{ param($message) $sent.Add($message) }
Assert-Equal (Invoke-Internal $history Send @('   ',$send)) $false
foreach ($n in 1..12) {
    Assert-Equal (Invoke-Internal $history Send @("message $n",$send)) $true
}
Assert-Equal $sent.Count 12
$draft = New-Editor '' 256 $false
Invoke-Internal $draft Insert @('unfinished')
Invoke-Internal $draft Select @(3,3)
$current = $draft
foreach ($n in 12..3) {
    $current = Invoke-Internal $history Browse @($current,$true)
    Assert-Equal (Get-Draft $current) "message $n"
}
Assert-Equal (Get-Draft (Invoke-Internal $history Browse @($current,$true))) 'message 3'
foreach ($n in 1..10) { $current = Invoke-Internal $history Browse @($current,$false) }
Assert-Equal (Get-Draft $current) 'unfinished'
Assert-Equal (Invoke-Internal $current get_Caret @()) 3
Assert-Equal $sent.Count 12
Invoke-Internal $history SetWorld @([single]100)
Assert-Equal (Get-Draft (Invoke-Internal $history Browse @($draft,$true))) 'unfinished'

$names = [string[]]@('Alice','Ally','Alan Smith','ALICE','Alina','Bob')
# Physical Tab and a click on the first prediction both dispatch pick0.
$edit = New-Editor '' 256 $false
Invoke-Internal $edit Insert @('Hi @ali')
Assert-Equal (Invoke-Internal $edit Mention @(,$names)) $true
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'Hi @Alice '
$edit = New-Editor '' 256 $false
Invoke-Internal $edit Insert @('chilloutv')
Invoke-Internal $edit Predict @($predictor)
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'chilloutvr '
$edit = New-Editor 'selected' 256 $false
Invoke-Internal $edit Predict @($predictor)
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'selected'
Assert-Equal (Invoke-Internal $edit get_Selected @()) $true
$edit = New-Editor '' 256 $false
$edit.GetType().GetField('Comms',36).SetValue($edit,$true)
Assert-Equal (Invoke-Internal $edit Swipe @($predictor,'hello',$true,$false)) $true
Invoke-Internal $edit TypeKey @('2',$true,$false)
Invoke-Internal $edit Insert @('aL')
Assert-Equal (Invoke-Internal $edit Mention @(,$names)) $true
$options = $edit.GetType().GetField('Choices',36).GetValue($edit)
Assert-Equal ($options -join ',') '@Ally,@Alice,@Alina'
Invoke-Internal $edit Choose @(1)
Assert-Equal (Get-Draft $edit) 'Hello @Alice '
Assert-Equal (Invoke-Internal $edit Mention @(,$names)) $false
Invoke-Internal $edit Insert @('@alan s')
Assert-Equal (Invoke-Internal $edit Mention @(,$names)) $true
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'Hello @Alice @Alan Smith '
Invoke-Internal $edit TypeKey @(',',$false,$false)
Assert-Equal (Get-Draft $edit) 'Hello @Alice @Alan Smith,'
Invoke-Internal $edit Insert @('mail@al')
Assert-Equal (Invoke-Internal $edit Mention @(,$names)) $false

function New-TypedWord([string]$word,[bool]$automatic) {
    $e = New-Editor '' 0 $false
    $e.GetType().GetField('AutoCorrect',36).SetValue($e,$automatic)
    foreach ($c in $word.ToCharArray()) {
        $null = Invoke-Internal $e TypeKey @([string]$c,$false,$false)
        $null = Invoke-Internal $e Predict @($predictor)
    }
    return $e
}
$edit = New-TypedWord 'teh' $false
Assert-Equal ($edit.GetType().GetField('Choices',36).GetValue($edit)[0]) 'The'
Invoke-Internal $edit TypeKey @(' ',$false,$false)
Assert-Equal (Get-Draft $edit) 'Teh '
$edit = New-TypedWord 'freind' $false
Invoke-Internal $edit Choose @(0)
Assert-Equal (Get-Draft $edit) 'Friend '
Invoke-Internal $edit TypeKey @('!',$false,$false)
Assert-Equal (Get-Draft $edit) 'Friend!'
$edit = New-TypedWord 'teh cat adn teh' $true
Invoke-Internal $edit TypeKey @('.',$false,$false)
Assert-Equal (Get-Draft $edit) 'The cat and the.'
$edit = New-TypedWord 'wrold' $true
Invoke-Internal $edit ApplyCorrection @(0)
Assert-Equal (Get-Draft $edit) 'World'
$edit = New-TypedWord 'keybaord' $true
Assert-Equal ($edit.GetType().GetField('Choices',36).GetValue($edit)[0]) 'Keyboard'
Invoke-Internal $edit TapSpace @([single]1)
Assert-Equal (Get-Draft $edit) 'Keybaord '
foreach ($word in 'form','hell','@teh','https://teh') {
    $edit = New-TypedWord $word $true
    Assert-Equal (Invoke-Internal $edit get_HasCorrection @()) $false
}
'SwiftKeys offline checks passed.'
