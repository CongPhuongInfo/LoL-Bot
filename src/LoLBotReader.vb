Imports Microsoft.VisualBasic
Imports System
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices
Imports System.Diagnostics
Imports System.Windows.Forms
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Threading
Imports OpenCvSharp
Imports Tesseract

' =============================================================================
'  LoLBot.vb  -  Bot League of Legends (VN Server)
'  Kien truc giong VLTKBotReader:
'    - Doc HP/Mana/EXP bar qua color-ratio (CaptureRegion + pixel scan)
'    - Detect Minion / Champion / Skillshot qua OpenCV template matching
'    - Record & Replay waypoint + key, luu JSON theo map
'    - 3 che do input: RealMouse / PostMessage / SendMessage
'    - Process selector, auto-detect cua so LoL (League of Legends.exe)
'
'  HUD LoL 1920x1080 (mac dinh):
'    HP   bar : (690, 1044, 540, 14)  <- thanh xanh la phia duoi giua
'    Mana bar : (690, 1060, 540, 10)  <- thanh xanh duong
'    EXP  bar : (0,   1072, 1920, 6)  <- thanh xanh toan man hinh phia duoi cung
'
'  Champ HUD icon HP (small):
'    HP   icon: (95, 1036, 130, 8)
' =============================================================================

Public Class LoLBot
    Inherits Form

#Region "Windows API"
    <DllImport("user32.dll")>
    Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef rc As RECT) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetClientRect(hWnd As IntPtr, ByRef rc As RECT) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function ClientToScreen(hWnd As IntPtr, ByRef pt As POINT) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function SetForegroundWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function SetWindowsHookEx(idHook As Integer,
                                              lpfn As LowLevelProc,
                                              hMod As IntPtr,
                                              dwThreadId As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function UnhookWindowsHookEx(hhk As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function CallNextHookEx(hhk As IntPtr, nCode As Integer,
                                            wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Auto)>
    Private Shared Function GetModuleHandle(lpModuleName As String) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function SendMessage(hWnd As IntPtr, Msg As UInteger,
                                         wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function PostMessage(hWnd As IntPtr, Msg As UInteger,
                                         wParam As IntPtr, lParam As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetCursorPos(ByRef pt As POINT) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Function SetCursorPos(x As Integer, y As Integer) As Boolean
    End Function

    <DllImport("user32.dll")>
    Private Shared Sub mouse_event(dwFlags As UInteger, dx As Integer, dy As Integer,
                                    dwData As UInteger, dwExtraInfo As IntPtr)
    End Sub

    <DllImport("user32.dll")>
    Private Shared Sub keybd_event(bVk As Byte, bScan As Byte,
                                    dwFlags As UInteger, dwExtraInfo As IntPtr)
    End Sub

    <DllImport("user32.dll")>
    Private Shared Function FindWindow(lpClassName As String, lpWindowName As String) As IntPtr
    End Function

    Private Const WH_MOUSE_LL    As Integer = 14
    Private Const WH_KEYBOARD_LL As Integer = 13
    Private Const WM_LBUTTONDOWN As UInteger = &H201
    Private Const WM_RBUTTONDOWN As UInteger = &H204
    Private Const WM_KEYDOWN     As UInteger = &H100
    Private Const WM_KEYUP       As UInteger = &H101
    Private Const MOUSEEVENTF_LEFTDOWN  As UInteger = &H2
    Private Const MOUSEEVENTF_LEFTUP    As UInteger = &H4
    Private Const MOUSEEVENTF_RIGHTDOWN As UInteger = &H8
    Private Const MOUSEEVENTF_RIGHTUP   As UInteger = &H10
    Private Const KEYEVENTF_KEYUP As UInteger = &H2

    Private Delegate Function LowLevelProc(nCode As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr

    <StructLayout(LayoutKind.Sequential)>
    Public Structure RECT
        Public Left, Top, Right, Bottom As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure POINT
        Public X, Y As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure MSLLHOOKSTRUCT
        Public pt        As POINT
        Public mouseData As UInteger
        Public flags     As UInteger
        Public time      As UInteger
        Public dwExtraInfo As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Public Structure KBDLLHOOKSTRUCT
        Public vkCode      As UInteger
        Public scanCode    As UInteger
        Public flags       As UInteger
        Public time        As UInteger
        Public dwExtraInfo As IntPtr
    End Structure
#End Region

#Region "Data Models"
    ' ----- Input mode -----
    Public Enum InputMode
        RealMouse    ' SetCursorPos + mouse_event (thuc te)
        PostMsg      ' PostMessage den cua so game (nhanh, background)
        SendMsg      ' SendMessage dong bo
    End Enum

    ' ----- Record / Replay -----
    Public Enum ActionType
        MouseMove
        MouseLeftClick
        MouseRightClick
        KeyPress
        Delay
        UseSkill      ' A/Q/W/E/R/D/F
        BuyItem       ' mo shop + mua item
    End Enum

    Public Class RecordedAction
        Public Property Type      As ActionType
        Public Property X         As Integer
        Public Property Y         As Integer
        Public Property KeyCode   As Integer
        Public Property KeyName   As String
        Public Property DelayMs   As Long
        Public Property Timestamp As Long
        Public Property Comment   As String
    End Class

    Public Class ReplayFile
        Public Property Name        As String = "LoL Waypoint"
        Public Property GameProcess As String = "League of Legends"
        Public Property MapName     As String = "SummonersRift"
        Public Property CreatedAt   As String = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
        Public Property Resolution  As String = "1920x1080"
        Public Property Actions     As New List(Of RecordedAction)()
        Public Property LoopCount   As Integer = 1
    End Class

    ' ----- Detect result -----
    Public Class DetectResult
        Public Property Label    As String
        Public Property X        As Integer
        Public Property Y        As Integer
        Public Property W        As Integer
        Public Property H        As Integer
        Public Property Score    As Double
        Public Property IsEnemy  As Boolean
    End Class
#End Region

#Region "Controls - Header"
    Private lblTitle     As Label
    Private lblProcess   As Label
    Private cmbProcess   As ComboBox
    Private btnRefresh   As Button
    Private btnActive    As Button
    Private lblWinInfo   As Label
    Private btnRedetect  As Button
    Private cmbInputMode As ComboBox
    Private lblInputMode As Label
#End Region

#Region "Controls - Stat Bars"
    Private grpStats     As GroupBox
    ' HP
    Private lblHpTitle   As Label
    Private lblHpVal     As Label
    Private pbHp         As ProgressBar
    Private txtHpX, txtHpY, txtHpW, txtHpH As TextBox
    Private btnPickHp    As Button
    ' Mana
    Private lblMpTitle   As Label
    Private lblMpVal     As Label
    Private pbMp         As ProgressBar
    Private txtMpX, txtMpY, txtMpW, txtMpH As TextBox
    Private btnPickMp    As Button
    ' EXP
    Private lblExpTitle  As Label
    Private lblExpVal    As Label
    Private pbExp        As ProgressBar
    Private txtExpX, txtExpY, txtExpW, txtExpH As TextBox
    Private btnPickExp   As Button
#End Region

#Region "Controls - Detect"
    Private grpDetect       As GroupBox
    Private chkDetectMinion As CheckBox
    Private chkDetectChamp  As CheckBox
    Private chkDetectSkill  As CheckBox
    Private lblDetectLog    As Label
    Private lstDetect       As ListBox
    Private btnClearDetect  As Button
    Private picPreview      As PictureBox   ' preview vung chup detect
    Private lblTemplateDir  As Label
    Private txtTemplateDir  As TextBox
    Private btnBrowseTemp   As Button
    Private lblThreshold    As Label
    Private txtThreshold    As TextBox
    Private chkAutoAttack   As CheckBox    ' tu dong click enemy neu detect
    Private chkAutoSkill    As CheckBox    ' tu dong Q khi sat ngay enemy
#End Region

#Region "Controls - Record/Replay"
    Private grpRecord       As GroupBox
    Private btnRecord       As Button
    Private btnStopRecord   As Button
    Private lblRecordStatus As Label
    Private chkRecordMouse  As CheckBox
    Private chkRecordKeys   As CheckBox
    Private chkRelative     As CheckBox

    Private btnSaveJson     As Button
    Private btnLoadJson     As Button
    Private txtJsonPath     As TextBox
    Private cmbProfiles     As ComboBox
    Private btnDeleteProfile As Button
    Private cmbMapProfile   As ComboBox
    Private lblMapProfile   As Label

    Private btnReplay       As Button
    Private btnStopReplay   As Button
    Private lblReplayStatus As Label
    Private nudLoopCount    As NumericUpDown
    Private lblLoop         As Label
    Private chkLoopInfinite As CheckBox
    Private txtReplaySpeed  As TextBox
    Private lblSpeed        As Label

    Private lstActions      As ListBox
    Private btnRemoveAction As Button
    Private btnClearAll     As Button
    Private btnAddDelay     As Button
    Private txtAddDelayMs   As TextBox
    Private lblActionCount  As Label
#End Region

#Region "Controls - Log"
    Private grpLog   As GroupBox
    Private txtLog   As RichTextBox
#End Region

#Region "State"
    Private tmrRead       As System.Windows.Forms.Timer
    Private tmrReplay     As System.Windows.Forms.Timer
    Private tmrDetect     As System.Windows.Forms.Timer
    Private _running      As Boolean = False
    Private _recording    As Boolean = False
    Private _replaying    As Boolean = False

    Private _mouseHook    As IntPtr = IntPtr.Zero
    Private _keyboardHook As IntPtr = IntPtr.Zero
    Private _mouseProc    As LowLevelProc
    Private _keyProc      As LowLevelProc

    Private _currentSession As ReplayFile
    Private _recordStartMs  As Long
    Private _lastActionMs   As Long

    Private _replayIndex    As Integer = 0
    Private _replayLoop     As Integer = 0
    Private _replayDelay    As Long = 0
    Private _replayLastTime As Long = 0
    Private _replaySpeed    As Double = 1.0
    Private _replayThread   As Thread = Nothing   ' background thread de khong chiem UI

    Private _profiles    As New List(Of String)()
    Private _profilesDir As String

    Private _ocrEngine   As TesseractEngine = Nothing
    Private _detectedWinW As Integer = 0
    Private _detectedWinH As Integer = 0
    Private _inputMode    As InputMode = InputMode.RealMouse

    ' === LoL HUD defaults (1920x1080) ===
    ' HP bar: thanh xanh la sat phong nhan duoi giua man hinh
    Private Const BASE_W As Integer = 1920
    Private Const BASE_H As Integer = 1080

    Private Const DEF_HP_X  As String = "690"
    Private Const DEF_HP_Y  As String = "1044"
    Private Const DEF_HP_W  As String = "540"
    Private Const DEF_HP_H  As String = "14"

    ' Mana bar: thanh xanh duong ngay duoi HP
    Private Const DEF_MP_X  As String = "690"
    Private Const DEF_MP_Y  As String = "1060"
    Private Const DEF_MP_W  As String = "540"
    Private Const DEF_MP_H  As String = "10"

    ' EXP bar: day man hinh, rong toan bo
    Private Const DEF_EXP_X As String = "0"
    Private Const DEF_EXP_Y As String = "1072"
    Private Const DEF_EXP_W As String = "1920"
    Private Const DEF_EXP_H As String = "6"

    ' Template detect
    Private _templateDir  As String = ""
    Private _threshold    As Double = 0.75
    Private _lastDetected As New List(Of DetectResult)()

    Private _lastMousePt As New System.Drawing.Point(-9999, -9999)
    Private Const MOUSE_MOVE_THRESHOLD As Integer = 6
#End Region

    Public Sub New()
        _profilesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles")
        If Not Directory.Exists(_profilesDir) Then Directory.CreateDirectory(_profilesDir)
        _templateDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "templates")
        If Not Directory.Exists(_templateDir) Then Directory.CreateDirectory(_templateDir)

        _currentSession = New ReplayFile()
        InitUI()
        RefreshProcessList()
        DetectAndApplyWindowSize()
        InitOcr()
        LoadProfileList()
    End Sub

#Region "UI Init"
    Private Sub InitUI()
        Me.Text       = "LoL Bot - League of Legends VN"
        Me.Size       = New System.Drawing.Size(980, 1082)
        Me.BackColor  = Color.FromArgb(8, 8, 18)
        Me.ForeColor  = Color.FromArgb(200, 200, 230)
        Me.FormBorderStyle = FormBorderStyle.FixedSingle
        Me.MaximizeBox = False
        Me.StartPosition = FormStartPosition.CenterScreen

        ' ========== TITLE ==========
        lblTitle = New Label()
        lblTitle.Text      = "⚔  LEAGUE OF LEGENDS BOT  [VN]"
        lblTitle.Font      = New Font("Consolas", 15, FontStyle.Bold)
        lblTitle.ForeColor = Color.FromArgb(200, 155, 60)
        lblTitle.Location  = New System.Drawing.Point(14, 8)
        lblTitle.Size      = New System.Drawing.Size(700, 30)
        Me.Controls.Add(lblTitle)

        ' ========== PROCESS ROW (dong 1) ==========
        lblProcess = New Label() : lblProcess.Text = "Process:"
        lblProcess.Location = New System.Drawing.Point(14, 50)
        lblProcess.Size     = New System.Drawing.Size(64, 22)
        lblProcess.Font     = New Font("Consolas", 9)
        Me.Controls.Add(lblProcess)

        cmbProcess = New ComboBox()
        cmbProcess.Location      = New System.Drawing.Point(82, 48)
        cmbProcess.Size          = New System.Drawing.Size(200, 22)
        cmbProcess.BackColor     = Color.FromArgb(20, 20, 38)
        cmbProcess.ForeColor     = Color.FromArgb(200, 210, 255)
        cmbProcess.Font          = New Font("Consolas", 9)
        cmbProcess.DropDownStyle = ComboBoxStyle.DropDownList
        AddHandler cmbProcess.SelectedIndexChanged, AddressOf OnProcessSelected
        Me.Controls.Add(cmbProcess)

        btnRefresh = MakeBtn("↺", 288, 47, 28, 24)
        AddHandler btnRefresh.Click, AddressOf OnRefreshProcess
        Me.Controls.Add(btnRefresh)

        btnActive = MakeBtn("▶  ACTIVE", 322, 44, 110, 28)
        btnActive.BackColor = Color.FromArgb(20, 60, 20)
        btnActive.ForeColor = Color.FromArgb(80, 220, 80)
        btnActive.Font      = New Font("Consolas", 9, FontStyle.Bold)
        AddHandler btnActive.Click, AddressOf OnToggleActive
        Me.Controls.Add(btnActive)

        ' Input mode
        lblInputMode = New Label() : lblInputMode.Text = "Input:"
        lblInputMode.Location = New System.Drawing.Point(440, 52)
        lblInputMode.Size     = New System.Drawing.Size(44, 18)
        lblInputMode.Font     = New Font("Consolas", 8)
        Me.Controls.Add(lblInputMode)

        cmbInputMode = New ComboBox()
        cmbInputMode.Location      = New System.Drawing.Point(486, 49)
        cmbInputMode.Size          = New System.Drawing.Size(126, 22)
        cmbInputMode.BackColor     = Color.FromArgb(20, 20, 38)
        cmbInputMode.ForeColor     = Color.FromArgb(180, 180, 255)
        cmbInputMode.Font          = New Font("Consolas", 8)
        cmbInputMode.DropDownStyle = ComboBoxStyle.DropDownList
        cmbInputMode.Items.AddRange(New Object() {"RealMouse", "PostMessage", "SendMessage"})
        cmbInputMode.SelectedIndex = 0
        AddHandler cmbInputMode.SelectedIndexChanged, AddressOf OnInputModeChanged
        Me.Controls.Add(cmbInputMode)

        ' ========== WINDOW INFO ROW (dong 2) ==========
        lblWinInfo = New Label()
        lblWinInfo.Text      = "Window: (chua detect)"
        lblWinInfo.Location  = New System.Drawing.Point(14, 80)
        lblWinInfo.Size      = New System.Drawing.Size(320, 18)
        lblWinInfo.Font      = New Font("Consolas", 8)
        lblWinInfo.ForeColor = Color.FromArgb(60, 120, 220)
        Me.Controls.Add(lblWinInfo)

        btnRedetect = MakeBtn("⟳ detect", 340, 76, 90, 24)
        btnRedetect.BackColor = Color.FromArgb(16, 30, 60)
        btnRedetect.ForeColor = Color.FromArgb(60, 160, 255)
        btnRedetect.Font      = New Font("Consolas", 8, FontStyle.Bold)
        AddHandler btnRedetect.Click, Sub() DetectAndApplyWindowSize()
        Me.Controls.Add(btnRedetect)

        ' ========== STAT BARS GROUP ==========
        grpStats = New GroupBox()
        grpStats.Text      = "Thanh chi so (HP / Mana / EXP)  |  X, Y, W, H  [relative to game window]"
        grpStats.Location  = New System.Drawing.Point(10, 108)
        grpStats.Size      = New System.Drawing.Size(956, 136)
        grpStats.ForeColor = Color.FromArgb(100, 100, 180)
        grpStats.Font      = New Font("Consolas", 8)
        Me.Controls.Add(grpStats)

        ' HP row
        lblHpTitle = MakeLbl("HP:", 8, 22, 30) : grpStats.Controls.Add(lblHpTitle)
        lblHpTitle.ForeColor = Color.FromArgb(80, 200, 80)
        pbHp = MakeBar(8, 38, 180) : grpStats.Controls.Add(pbHp)
        lblHpVal = MakeLbl("0%", 196, 38, 50) : grpStats.Controls.Add(lblHpVal)
        lblHpVal.ForeColor = Color.FromArgb(80, 220, 100)
        ' region boxes
        grpStats.Controls.Add(MakeLbl("X", 265, 22, 12))
        txtHpX = MakeBox(DEF_HP_X, 280, 18) : grpStats.Controls.Add(txtHpX)
        grpStats.Controls.Add(MakeLbl("Y", 338, 22, 12))
        txtHpY = MakeBox(DEF_HP_Y, 352, 18) : grpStats.Controls.Add(txtHpY)
        grpStats.Controls.Add(MakeLbl("W", 410, 22, 14))
        txtHpW = MakeBox(DEF_HP_W, 426, 18) : grpStats.Controls.Add(txtHpW)
        grpStats.Controls.Add(MakeLbl("H", 484, 22, 12))
        txtHpH = MakeBox(DEF_HP_H, 498, 18) : grpStats.Controls.Add(txtHpH)
        btnPickHp = MakeBtn("Pick", 558, 18, 44, 22)
        AddHandler btnPickHp.Click, Sub() StartPick("hp")
        grpStats.Controls.Add(btnPickHp)
        grpStats.Controls.Add(MakeHint("Thanh xanh la (HP) duoi giua HUD - LoL 1920x1080", 610, 22))

        ' Mana row
        lblMpTitle = MakeLbl("MP:", 8, 52, 30) : grpStats.Controls.Add(lblMpTitle)
        lblMpTitle.ForeColor = Color.FromArgb(80, 120, 255)
        pbMp = MakeBar(8, 68, 180) : grpStats.Controls.Add(pbMp)
        lblMpVal = MakeLbl("0%", 196, 68, 50) : grpStats.Controls.Add(lblMpVal)
        lblMpVal.ForeColor = Color.FromArgb(80, 140, 255)
        grpStats.Controls.Add(MakeLbl("X", 265, 52, 12))
        txtMpX = MakeBox(DEF_MP_X, 280, 48) : grpStats.Controls.Add(txtMpX)
        grpStats.Controls.Add(MakeLbl("Y", 338, 52, 12))
        txtMpY = MakeBox(DEF_MP_Y, 352, 48) : grpStats.Controls.Add(txtMpY)
        grpStats.Controls.Add(MakeLbl("W", 410, 52, 14))
        txtMpW = MakeBox(DEF_MP_W, 426, 48) : grpStats.Controls.Add(txtMpW)
        grpStats.Controls.Add(MakeLbl("H", 484, 52, 12))
        txtMpH = MakeBox(DEF_MP_H, 498, 48) : grpStats.Controls.Add(txtMpH)
        btnPickMp = MakeBtn("Pick", 558, 48, 44, 22)
        AddHandler btnPickMp.Click, Sub() StartPick("mp")
        grpStats.Controls.Add(btnPickMp)
        grpStats.Controls.Add(MakeHint("Thanh xanh duong (Mana) ngay duoi HP", 610, 52))

        ' EXP row
        lblExpTitle = MakeLbl("EXP:", 8, 82, 34) : grpStats.Controls.Add(lblExpTitle)
        lblExpTitle.ForeColor = Color.FromArgb(160, 120, 255)
        pbExp = MakeBar(8, 98, 180) : grpStats.Controls.Add(pbExp)
        lblExpVal = MakeLbl("0%", 196, 98, 50) : grpStats.Controls.Add(lblExpVal)
        lblExpVal.ForeColor = Color.FromArgb(180, 140, 255)
        grpStats.Controls.Add(MakeLbl("X", 265, 82, 12))
        txtExpX = MakeBox(DEF_EXP_X, 280, 78) : grpStats.Controls.Add(txtExpX)
        grpStats.Controls.Add(MakeLbl("Y", 338, 82, 12))
        txtExpY = MakeBox(DEF_EXP_Y, 352, 78) : grpStats.Controls.Add(txtExpY)
        grpStats.Controls.Add(MakeLbl("W", 410, 82, 14))
        txtExpW = MakeBox(DEF_EXP_W, 426, 78) : grpStats.Controls.Add(txtExpW)
        grpStats.Controls.Add(MakeLbl("H", 484, 82, 12))
        txtExpH = MakeBox(DEF_EXP_H, 498, 78) : grpStats.Controls.Add(txtExpH)
        btnPickExp = MakeBtn("Pick", 558, 78, 44, 22)
        AddHandler btnPickExp.Click, Sub() StartPick("exp")
        grpStats.Controls.Add(btnPickExp)
        grpStats.Controls.Add(MakeHint("Thanh EXP day toan bo day man hinh", 610, 82))

        ' ========== DETECT GROUP ==========
        grpDetect = New GroupBox()
        grpDetect.Text     = "Phat hien (OpenCV Template Matching)  -  Minion / Tuong / Skillshot"
        grpDetect.Location = New System.Drawing.Point(10, 254)
        grpDetect.Size     = New System.Drawing.Size(956, 270)
        grpDetect.ForeColor = Color.FromArgb(140, 80, 180)
        grpDetect.Font     = New Font("Consolas", 8)
        Me.Controls.Add(grpDetect)

        ' Template dir
        lblTemplateDir = MakeLbl("Template:", 8, 22, 70) : grpDetect.Controls.Add(lblTemplateDir)
        txtTemplateDir = New TextBox()
        txtTemplateDir.Text      = _templateDir
        txtTemplateDir.Location  = New System.Drawing.Point(82, 18)
        txtTemplateDir.Size      = New System.Drawing.Size(500, 20)
        txtTemplateDir.BackColor = Color.FromArgb(16, 14, 26)
        txtTemplateDir.ForeColor = Color.FromArgb(180, 180, 255)
        txtTemplateDir.Font      = New Font("Consolas", 8)
        grpDetect.Controls.Add(txtTemplateDir)

        btnBrowseTemp = MakeBtn("...", 590, 18, 36, 22)
        AddHandler btnBrowseTemp.Click, AddressOf OnBrowseTemplates
        grpDetect.Controls.Add(btnBrowseTemp)

        ' Threshold
        lblThreshold = MakeLbl("Match%:", 640, 22, 60) : grpDetect.Controls.Add(lblThreshold)
        txtThreshold = New TextBox()
        txtThreshold.Text      = "0.75"
        txtThreshold.Location  = New System.Drawing.Point(704, 18)
        txtThreshold.Size      = New System.Drawing.Size(50, 20)
        txtThreshold.BackColor = Color.FromArgb(16, 14, 26)
        txtThreshold.ForeColor = Color.FromArgb(200, 200, 255)
        txtThreshold.Font      = New Font("Consolas", 8)
        grpDetect.Controls.Add(txtThreshold)

        ' Detect checkboxes
        chkDetectMinion = New CheckBox()
        chkDetectMinion.Text      = "Minion"
        chkDetectMinion.Location  = New System.Drawing.Point(8, 46)
        chkDetectMinion.Size      = New System.Drawing.Size(80, 18)
        chkDetectMinion.ForeColor = Color.FromArgb(60, 200, 60)
        chkDetectMinion.Font      = New Font("Consolas", 8)
        chkDetectMinion.Checked   = True
        grpDetect.Controls.Add(chkDetectMinion)

        chkDetectChamp = New CheckBox()
        chkDetectChamp.Text      = "Champion"
        chkDetectChamp.Location  = New System.Drawing.Point(96, 46)
        chkDetectChamp.Size      = New System.Drawing.Size(90, 18)
        chkDetectChamp.ForeColor = Color.FromArgb(255, 80, 80)
        chkDetectChamp.Font      = New Font("Consolas", 8)
        grpDetect.Controls.Add(chkDetectChamp)

        chkDetectSkill = New CheckBox()
        chkDetectSkill.Text      = "Skillshot"
        chkDetectSkill.Location  = New System.Drawing.Point(194, 46)
        chkDetectSkill.Size      = New System.Drawing.Size(90, 18)
        chkDetectSkill.ForeColor = Color.FromArgb(255, 200, 60)
        chkDetectSkill.Font      = New Font("Consolas", 8)
        grpDetect.Controls.Add(chkDetectSkill)

        chkAutoAttack = New CheckBox()
        chkAutoAttack.Text      = "AutoAttack enemy"
        chkAutoAttack.Location  = New System.Drawing.Point(292, 46)
        chkAutoAttack.Size      = New System.Drawing.Size(140, 18)
        chkAutoAttack.ForeColor = Color.FromArgb(255, 130, 60)
        chkAutoAttack.Font      = New Font("Consolas", 8)
        grpDetect.Controls.Add(chkAutoAttack)

        chkAutoSkill = New CheckBox()
        chkAutoSkill.Text      = "AutoSkill (Q) on enemy"
        chkAutoSkill.Location  = New System.Drawing.Point(440, 46)
        chkAutoSkill.Size      = New System.Drawing.Size(170, 18)
        chkAutoSkill.ForeColor = Color.FromArgb(255, 200, 100)
        chkAutoSkill.Font      = New Font("Consolas", 8)
        grpDetect.Controls.Add(chkAutoSkill)

        btnClearDetect = MakeBtn("Xoa log", 760, 44, 80, 22)
        AddHandler btnClearDetect.Click, Sub() lstDetect.Items.Clear()
        grpDetect.Controls.Add(btnClearDetect)

        ' Preview
        picPreview = New PictureBox()
        picPreview.Location   = New System.Drawing.Point(8, 70)
        picPreview.Size       = New System.Drawing.Size(280, 180)
        picPreview.BackColor  = Color.Black
        picPreview.BorderStyle = BorderStyle.FixedSingle
        picPreview.SizeMode   = PictureBoxSizeMode.Zoom
        grpDetect.Controls.Add(picPreview)

        lblDetectLog = MakeLbl("Ket qua detect:", 298, 70, 160)
        lblDetectLog.ForeColor = Color.FromArgb(140, 80, 200)
        grpDetect.Controls.Add(lblDetectLog)

        lstDetect = New ListBox()
        lstDetect.Location      = New System.Drawing.Point(298, 86)
        lstDetect.Size          = New System.Drawing.Size(650, 164)
        lstDetect.BackColor     = Color.FromArgb(10, 8, 20)
        lstDetect.ForeColor     = Color.FromArgb(180, 180, 255)
        lstDetect.Font          = New Font("Consolas", 8)
        lstDetect.SelectionMode = SelectionMode.None
        grpDetect.Controls.Add(lstDetect)

        ' ========== RECORD / REPLAY GROUP ==========
        grpRecord = New GroupBox()
        grpRecord.Text     = "Record / Replay Waypoint  (JSON per map)"
        grpRecord.Location = New System.Drawing.Point(10, 534)
        grpRecord.Size     = New System.Drawing.Size(956, 470)
        grpRecord.ForeColor = Color.FromArgb(80, 130, 200)
        grpRecord.Font     = New Font("Consolas", 8)
        Me.Controls.Add(grpRecord)

        ' Record buttons
        btnRecord = MakeBtn("⏺  RECORD", 8, 20, 120, 30)
        btnRecord.BackColor = Color.FromArgb(70, 20, 20)
        btnRecord.ForeColor = Color.FromArgb(255, 80, 80)
        btnRecord.Font      = New Font("Consolas", 9, FontStyle.Bold)
        AddHandler btnRecord.Click, AddressOf OnStartRecord
        grpRecord.Controls.Add(btnRecord)

        btnStopRecord = MakeBtn("⏹  STOP REC", 136, 20, 120, 30)
        btnStopRecord.BackColor = Color.FromArgb(40, 40, 40)
        btnStopRecord.ForeColor = Color.FromArgb(120, 120, 120)
        btnStopRecord.Enabled   = False
        AddHandler btnStopRecord.Click, AddressOf OnStopRecord
        grpRecord.Controls.Add(btnStopRecord)

        chkRecordMouse = New CheckBox()
        chkRecordMouse.Text      = "Mouse"
        chkRecordMouse.Location  = New System.Drawing.Point(265, 25)
        chkRecordMouse.Size      = New System.Drawing.Size(68, 18)
        chkRecordMouse.ForeColor = Color.FromArgb(160, 160, 220)
        chkRecordMouse.Font      = New Font("Consolas", 8)
        chkRecordMouse.Checked   = True
        grpRecord.Controls.Add(chkRecordMouse)

        chkRecordKeys = New CheckBox()
        chkRecordKeys.Text      = "Keys"
        chkRecordKeys.Location  = New System.Drawing.Point(340, 25)
        chkRecordKeys.Size      = New System.Drawing.Size(60, 18)
        chkRecordKeys.ForeColor = Color.FromArgb(160, 160, 220)
        chkRecordKeys.Font      = New Font("Consolas", 8)
        chkRecordKeys.Checked   = True
        grpRecord.Controls.Add(chkRecordKeys)

        chkRelative = New CheckBox()
        chkRelative.Text      = "Relative coords"
        chkRelative.Location  = New System.Drawing.Point(408, 25)
        chkRelative.Size      = New System.Drawing.Size(120, 18)
        chkRelative.ForeColor = Color.FromArgb(200, 160, 80)
        chkRelative.Font      = New Font("Consolas", 8)
        chkRelative.Checked   = True
        grpRecord.Controls.Add(chkRelative)

        lblRecordStatus = New Label()
        lblRecordStatus.Text      = "Chua ghi."
        lblRecordStatus.Location  = New System.Drawing.Point(536, 27)
        lblRecordStatus.Size      = New System.Drawing.Size(410, 18)
        lblRecordStatus.Font      = New Font("Consolas", 8)
        lblRecordStatus.ForeColor = Color.FromArgb(120, 120, 160)
        grpRecord.Controls.Add(lblRecordStatus)

        ' Map + Profile row
        lblMapProfile = MakeLbl("Map:", 8, 60, 32)
        lblMapProfile.ForeColor = Color.FromArgb(140, 130, 200)
        grpRecord.Controls.Add(lblMapProfile)

        cmbMapProfile = New ComboBox()
        cmbMapProfile.Location      = New System.Drawing.Point(44, 56)
        cmbMapProfile.Size          = New System.Drawing.Size(160, 22)
        cmbMapProfile.BackColor     = Color.FromArgb(14, 14, 28)
        cmbMapProfile.ForeColor     = Color.FromArgb(180, 180, 255)
        cmbMapProfile.Font          = New Font("Consolas", 8)
        cmbMapProfile.DropDownStyle = ComboBoxStyle.DropDown
        cmbMapProfile.Items.AddRange(New Object() {"SummonersRift", "ARAM", "TFT", "Custom"})
        cmbMapProfile.SelectedIndex = 0
        grpRecord.Controls.Add(cmbMapProfile)

        ' JSON file controls
        grpRecord.Controls.Add(MakeLbl("File:", 214, 60, 32))
        txtJsonPath = New TextBox()
        txtJsonPath.Text      = "replay_lol.json"
        txtJsonPath.Location  = New System.Drawing.Point(250, 56)
        txtJsonPath.Size      = New System.Drawing.Size(240, 20)
        txtJsonPath.BackColor = Color.FromArgb(14, 14, 28)
        txtJsonPath.ForeColor = Color.FromArgb(200, 200, 255)
        txtJsonPath.Font      = New Font("Consolas", 8)
        grpRecord.Controls.Add(txtJsonPath)

        btnSaveJson = MakeBtn("💾 Luu", 498, 54, 72, 26)
        btnSaveJson.BackColor = Color.FromArgb(20, 50, 30)
        btnSaveJson.ForeColor = Color.FromArgb(80, 220, 120)
        AddHandler btnSaveJson.Click, AddressOf OnSaveJson
        grpRecord.Controls.Add(btnSaveJson)

        btnLoadJson = MakeBtn("📂 Tai", 578, 54, 72, 26)
        btnLoadJson.BackColor = Color.FromArgb(20, 30, 60)
        btnLoadJson.ForeColor = Color.FromArgb(80, 160, 255)
        AddHandler btnLoadJson.Click, AddressOf OnLoadJson
        grpRecord.Controls.Add(btnLoadJson)

        ' Profiles combo
        grpRecord.Controls.Add(MakeLbl("Profiles:", 658, 60, 60))
        cmbProfiles = New ComboBox()
        cmbProfiles.Location      = New System.Drawing.Point(722, 56)
        cmbProfiles.Size          = New System.Drawing.Size(160, 22)
        cmbProfiles.BackColor     = Color.FromArgb(14, 14, 28)
        cmbProfiles.ForeColor     = Color.FromArgb(200, 200, 255)
        cmbProfiles.Font          = New Font("Consolas", 8)
        cmbProfiles.DropDownStyle = ComboBoxStyle.DropDownList
        AddHandler cmbProfiles.SelectedIndexChanged, AddressOf OnProfileSelected
        grpRecord.Controls.Add(cmbProfiles)

        btnDeleteProfile = MakeBtn("✕", 890, 54, 30, 26)
        btnDeleteProfile.BackColor = Color.FromArgb(60, 18, 18)
        btnDeleteProfile.ForeColor = Color.FromArgb(255, 80, 80)
        AddHandler btnDeleteProfile.Click, AddressOf OnDeleteProfile
        grpRecord.Controls.Add(btnDeleteProfile)

        ' Replay controls
        grpRecord.Controls.Add(MakeLbl("Loop:", 8, 96, 42))

        nudLoopCount = New NumericUpDown()
        nudLoopCount.Location  = New System.Drawing.Point(54, 93)
        nudLoopCount.Size      = New System.Drawing.Size(54, 22)
        nudLoopCount.Minimum   = 1
        nudLoopCount.Maximum   = 9999
        nudLoopCount.Value     = 1
        nudLoopCount.BackColor = Color.FromArgb(14, 14, 28)
        nudLoopCount.ForeColor = Color.FromArgb(200, 200, 255)
        nudLoopCount.Font      = New Font("Consolas", 9)
        grpRecord.Controls.Add(nudLoopCount)

        chkLoopInfinite = New CheckBox()
        chkLoopInfinite.Text      = "Vo han"
        chkLoopInfinite.Location  = New System.Drawing.Point(116, 95)
        chkLoopInfinite.Size      = New System.Drawing.Size(70, 18)
        chkLoopInfinite.ForeColor = Color.FromArgb(255, 180, 60)
        chkLoopInfinite.Font      = New Font("Consolas", 8)
        grpRecord.Controls.Add(chkLoopInfinite)

        grpRecord.Controls.Add(MakeLbl("Speed:", 198, 96, 50))
        txtReplaySpeed = New TextBox()
        txtReplaySpeed.Text      = "1.0"
        txtReplaySpeed.Location  = New System.Drawing.Point(252, 93)
        txtReplaySpeed.Size      = New System.Drawing.Size(48, 20)
        txtReplaySpeed.BackColor = Color.FromArgb(14, 14, 28)
        txtReplaySpeed.ForeColor = Color.FromArgb(200, 200, 255)
        txtReplaySpeed.Font      = New Font("Consolas", 9)
        grpRecord.Controls.Add(txtReplaySpeed)

        btnReplay = MakeBtn("▶  REPLAY", 308, 88, 120, 30)
        btnReplay.BackColor = Color.FromArgb(16, 40, 70)
        btnReplay.ForeColor = Color.FromArgb(60, 180, 255)
        btnReplay.Font      = New Font("Consolas", 9, FontStyle.Bold)
        AddHandler btnReplay.Click, AddressOf OnStartReplay
        grpRecord.Controls.Add(btnReplay)

        btnStopReplay = MakeBtn("⏹  STOP", 436, 88, 100, 30)
        btnStopReplay.BackColor = Color.FromArgb(40, 40, 40)
        btnStopReplay.ForeColor = Color.FromArgb(120, 120, 120)
        btnStopReplay.Enabled   = False
        AddHandler btnStopReplay.Click, AddressOf OnStopReplay
        grpRecord.Controls.Add(btnStopReplay)

        lblReplayStatus = New Label()
        lblReplayStatus.Text      = "Chua replay."
        lblReplayStatus.Location  = New System.Drawing.Point(544, 94)
        lblReplayStatus.Size      = New System.Drawing.Size(400, 18)
        lblReplayStatus.Font      = New Font("Consolas", 8)
        lblReplayStatus.ForeColor = Color.FromArgb(80, 140, 220)
        grpRecord.Controls.Add(lblReplayStatus)

        ' Action list header
        grpRecord.Controls.Add(MakeLbl("Danh sach hanh dong:", 8, 128, 160))

        lblActionCount = New Label()
        lblActionCount.Text      = "0 actions"
        lblActionCount.Location  = New System.Drawing.Point(176, 128)
        lblActionCount.Size      = New System.Drawing.Size(100, 16)
        lblActionCount.Font      = New Font("Consolas", 8)
        lblActionCount.ForeColor = Color.FromArgb(80, 200, 120)
        grpRecord.Controls.Add(lblActionCount)

        lstActions = New ListBox()
        lstActions.Location      = New System.Drawing.Point(8, 146)
        lstActions.Size          = New System.Drawing.Size(938, 250)
        lstActions.BackColor     = Color.FromArgb(10, 8, 22)
        lstActions.ForeColor     = Color.FromArgb(180, 180, 255)
        lstActions.Font          = New Font("Consolas", 8)
        lstActions.SelectionMode = SelectionMode.One
        grpRecord.Controls.Add(lstActions)

        ' Action edit buttons
        btnRemoveAction = MakeBtn("✕ Xoa dong", 8, 402, 100, 26)
        btnRemoveAction.BackColor = Color.FromArgb(60, 18, 18)
        btnRemoveAction.ForeColor = Color.FromArgb(255, 80, 80)
        AddHandler btnRemoveAction.Click, AddressOf OnRemoveAction
        grpRecord.Controls.Add(btnRemoveAction)

        grpRecord.Controls.Add(MakeLbl("Them delay (ms):", 118, 406, 130))
        txtAddDelayMs = New TextBox()
        txtAddDelayMs.Text      = "500"
        txtAddDelayMs.Location  = New System.Drawing.Point(254, 403)
        txtAddDelayMs.Size      = New System.Drawing.Size(56, 20)
        txtAddDelayMs.BackColor = Color.FromArgb(14, 14, 28)
        txtAddDelayMs.ForeColor = Color.FromArgb(200, 200, 255)
        txtAddDelayMs.Font      = New Font("Consolas", 9)
        grpRecord.Controls.Add(txtAddDelayMs)

        btnAddDelay = MakeBtn("+ Delay", 318, 401, 80, 26)
        btnAddDelay.BackColor = Color.FromArgb(36, 36, 16)
        btnAddDelay.ForeColor = Color.FromArgb(200, 180, 60)
        AddHandler btnAddDelay.Click, AddressOf OnAddManualDelay
        grpRecord.Controls.Add(btnAddDelay)

        btnClearAll = MakeBtn("🗑 Xoa tat ca", 850, 401, 100, 26)
        btnClearAll.BackColor = Color.FromArgb(60, 16, 16)
        btnClearAll.ForeColor = Color.FromArgb(255, 70, 60)
        AddHandler btnClearAll.Click, AddressOf OnClearAll
        grpRecord.Controls.Add(btnClearAll)

        ' ========== LOG ==========
        grpLog = New GroupBox()
        grpLog.Text     = "Log"
        grpLog.Location = New System.Drawing.Point(10, 1012)
        grpLog.Size     = New System.Drawing.Size(956, 32)
        grpLog.ForeColor = Color.FromArgb(70, 70, 100)
        grpLog.Font     = New Font("Consolas", 8)
        Me.Controls.Add(grpLog)

        txtLog = New RichTextBox()
        txtLog.Location   = New System.Drawing.Point(4, 14)
        txtLog.Size       = New System.Drawing.Size(946, 14)
        txtLog.BackColor  = Color.FromArgb(8, 6, 16)
        txtLog.ForeColor  = Color.FromArgb(130, 130, 180)
        txtLog.Font       = New Font("Consolas", 7)
        txtLog.ReadOnly   = True
        txtLog.ScrollBars = RichTextBoxScrollBars.None
        txtLog.Multiline  = False
        grpLog.Controls.Add(txtLog)

        Me.Size = New System.Drawing.Size(980, 1040)

        ' ========== TIMERS ==========
        tmrRead = New System.Windows.Forms.Timer()
        tmrRead.Interval = 800
        AddHandler tmrRead.Tick, AddressOf OnStatTick

        ' tmrReplay da chuyen sang background Thread (ReplayWorker) - khong dung timer nua
        tmrReplay = New System.Windows.Forms.Timer()   ' giu de khong loi bien, khong Start

        tmrDetect = New System.Windows.Forms.Timer()
        tmrDetect.Interval = 300
        AddHandler tmrDetect.Tick, AddressOf OnDetectTick
    End Sub
#End Region

#Region "UI Helpers"
    Private Function MakeBtn(txt As String, x As Integer, y As Integer,
                              w As Integer, h As Integer) As Button
        Dim b As New Button()
        b.Text       = txt
        b.Location   = New System.Drawing.Point(x, y)
        b.Size       = New System.Drawing.Size(w, h)
        b.BackColor  = Color.FromArgb(22, 22, 44)
        b.ForeColor  = Color.FromArgb(180, 180, 255)
        b.FlatStyle  = FlatStyle.Flat
        b.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 120)
        b.Font       = New Font("Consolas", 8, FontStyle.Bold)
        Return b
    End Function

    Private Function MakeLbl(txt As String, x As Integer, y As Integer, w As Integer) As Label
        Dim l As New Label()
        l.Text      = txt
        l.Location  = New System.Drawing.Point(x, y)
        l.Size      = New System.Drawing.Size(w, 18)
        l.ForeColor = Color.FromArgb(140, 130, 200)
        l.Font      = New Font("Consolas", 8, FontStyle.Bold)
        Return l
    End Function

    Private Function MakeBox(def As String, x As Integer, y As Integer) As TextBox
        Dim t As New TextBox()
        t.Text      = def
        t.Location  = New System.Drawing.Point(x, y)
        t.Size      = New System.Drawing.Size(52, 20)
        t.BackColor = Color.FromArgb(14, 12, 28)
        t.ForeColor = Color.FromArgb(200, 200, 255)
        t.Font      = New Font("Consolas", 8)
        t.TextAlign = HorizontalAlignment.Center
        Return t
    End Function

    Private Function MakeHint(txt As String, x As Integer, y As Integer) As Label
        Dim l As New Label()
        l.Text      = txt
        l.Location  = New System.Drawing.Point(x, y)
        l.Size      = New System.Drawing.Size(400, 14)
        l.ForeColor = Color.FromArgb(60, 60, 100)
        l.Font      = New Font("Consolas", 7)
        Return l
    End Function

    Private Function MakeBar(x As Integer, y As Integer, w As Integer) As ProgressBar
        Dim pb As New ProgressBar()
        pb.Location = New System.Drawing.Point(x, y)
        pb.Size     = New System.Drawing.Size(w, 12)
        pb.Minimum  = 0 : pb.Maximum = 100 : pb.Value = 0
        pb.Style    = ProgressBarStyle.Continuous
        Return pb
    End Function

    Private Sub UpdateActionList()
        lstActions.Items.Clear()
        For i As Integer = 0 To _currentSession.Actions.Count - 1
            lstActions.Items.Add(FormatAction(i, _currentSession.Actions(i)))
        Next
        lblActionCount.Text = _currentSession.Actions.Count & " actions"
    End Sub

    Private Shared Function FormatAction(idx As Integer, a As RecordedAction) As String
        Dim pre As String = String.Format("[{0:D4}] +{1,6}ms  ", idx, a.DelayMs)
        Select Case a.Type
            Case ActionType.MouseMove        : Return pre & String.Format("MOVE      ({0,5},{1,5})", a.X, a.Y)
            Case ActionType.MouseLeftClick   : Return pre & String.Format("L-CLICK   ({0,5},{1,5})", a.X, a.Y)
            Case ActionType.MouseRightClick  : Return pre & String.Format("R-CLICK   ({0,5},{1,5})", a.X, a.Y)
            Case ActionType.KeyPress         : Return pre & String.Format("KEY       [{0}]", a.KeyName)
            Case ActionType.Delay            : Return pre & String.Format("DELAY     {0}ms", a.DelayMs)
            Case ActionType.UseSkill         : Return pre & String.Format("SKILL     [{0}] @ ({1},{2})", a.KeyName, a.X, a.Y)
            Case ActionType.BuyItem          : Return pre & String.Format("BUY-ITEM  [{0}]", a.Comment)
            Case Else                        : Return pre & "???"
        End Select
    End Function
#End Region

#Region "Process / Window"
    Private Sub RefreshProcessList()
        cmbProcess.Items.Clear()
        Dim names As New List(Of String)()
        For Each p As Process In Process.GetProcesses()
            Try
                If p.MainWindowHandle <> IntPtr.Zero Then names.Add(p.ProcessName)
            Catch : End Try
        Next
        names.Sort()
        For Each n As String In names
            cmbProcess.Items.Add(n)
        Next
        ' Auto-select LoL process
        For i As Integer = 0 To cmbProcess.Items.Count - 1
            Dim nm As String = cmbProcess.Items(i).ToString().ToLower()
            If nm.Contains("league") OrElse nm.Contains("lol") OrElse
               nm.Contains("leagueoflegends") OrElse nm = "league of legends" Then
                cmbProcess.SelectedIndex = i : Exit For
            End If
        Next
        If cmbProcess.SelectedIndex < 0 AndAlso cmbProcess.Items.Count > 0 Then
            cmbProcess.SelectedIndex = 0
        End If
    End Sub

    Private Sub OnRefreshProcess(sender As Object, e As EventArgs)
        RefreshProcessList()
        Log("Da lam moi danh sach process.")
    End Sub

    Private Sub OnProcessSelected(sender As Object, e As EventArgs)
        DetectAndApplyWindowSize()
    End Sub

    Private Sub OnInputModeChanged(sender As Object, e As EventArgs)
        _inputMode = CType(cmbInputMode.SelectedIndex, InputMode)
        Log(String.Format("[Input] Che do: {0}", _inputMode.ToString()))
    End Sub

    Private Sub DetectAndApplyWindowSize()
        If cmbProcess.SelectedItem Is Nothing Then Return
        Dim procName As String = cmbProcess.SelectedItem.ToString()
        Dim procs() As Process = Process.GetProcessesByName(procName)
        If procs.Length = 0 Then Return
        Dim hWnd As IntPtr = procs(0).MainWindowHandle
        If hWnd = IntPtr.Zero Then Return
        ' Lay kich thuoc client area (khong tinh title bar / border)
        Dim clientRc As New RECT()
        GetClientRect(hWnd, clientRc)
        Dim winW As Integer = clientRc.Right
        Dim winH As Integer = clientRc.Bottom
        If winW < 200 OrElse winH < 200 Then Return
        _detectedWinW = winW : _detectedWinH = winH
        lblWinInfo.Text      = String.Format("Window: {0}x{1}  [{2}]", winW, winH, procName)
        lblWinInfo.ForeColor = Color.FromArgb(60, 220, 100)
        Dim sx As Double = winW / CDbl(BASE_W)
        Dim sy As Double = winH / CDbl(BASE_H)
        ScaleBoxes(txtHpX,  txtHpY,  txtHpW,  txtHpH,  DEF_HP_X,  DEF_HP_Y,  DEF_HP_W,  DEF_HP_H,  sx, sy)
        ScaleBoxes(txtMpX,  txtMpY,  txtMpW,  txtMpH,  DEF_MP_X,  DEF_MP_Y,  DEF_MP_W,  DEF_MP_H,  sx, sy)
        ScaleBoxes(txtExpX, txtExpY, txtExpW, txtExpH, DEF_EXP_X, DEF_EXP_Y, DEF_EXP_W, DEF_EXP_H, sx, sy)
        Log(String.Format("[Auto] Client {0}x{1} -> scale {2:F3}x{3:F3}", winW, winH, sx, sy))
    End Sub

    Private Shared Sub ScaleBoxes(txX As TextBox, txY As TextBox, txW As TextBox, txH As TextBox,
                                   defX As String, defY As String, defW As String, defH As String,
                                   sx As Double, sy As Double)
        Dim bx, by, bw, bh As Integer
        Integer.TryParse(defX, bx) : Integer.TryParse(defY, by)
        Integer.TryParse(defW, bw) : Integer.TryParse(defH, bh)
        txX.Text = CInt(Math.Round(bx * sx)).ToString()
        txY.Text = CInt(Math.Round(by * sy)).ToString()
        txW.Text = CInt(Math.Round(bw * sx)).ToString()
        txH.Text = CInt(Math.Round(bh * sy)).ToString()
    End Sub

    Private Function GetGameRect() As RECT
        Dim rc As New RECT()
        If cmbProcess.SelectedItem Is Nothing Then Return rc
        Dim procs() As Process = Process.GetProcessesByName(cmbProcess.SelectedItem.ToString())
        If procs.Length = 0 Then Return rc
        Dim hWnd As IntPtr = procs(0).MainWindowHandle
        If hWnd = IntPtr.Zero Then Return rc
        ' Dung ClientRect + ClientToScreen de lay vung game thuc su (khong tinh title bar/border)
        Dim clientRc As New RECT()
        GetClientRect(hWnd, clientRc)
        Dim origin As New POINT() With {.X = 0, .Y = 0}
        ClientToScreen(hWnd, origin)
        rc.Left   = origin.X
        rc.Top    = origin.Y
        rc.Right  = origin.X + clientRc.Right
        rc.Bottom = origin.Y + clientRc.Bottom
        Return rc
    End Function

    Private Function GetGameHwnd() As IntPtr
        If cmbProcess.SelectedItem Is Nothing Then Return IntPtr.Zero
        Dim procs() As Process = Process.GetProcessesByName(cmbProcess.SelectedItem.ToString())
        If procs.Length > 0 Then Return procs(0).MainWindowHandle
        Return IntPtr.Zero
    End Function
#End Region

#Region "OCR Init"
    Private Sub InitOcr()
        Try
            Dim tessDir As String = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tessdata")
            If Directory.Exists(tessDir) Then
                _ocrEngine = New TesseractEngine(tessDir, "vie+eng", EngineMode.Default)
                Log("[OCR] Tesseract khoi dong thanh cong (vie+eng).")
            Else
                Log("[OCR] Khong tim thay thu muc tessdata - OCR bi tat.")
            End If
        Catch ex As Exception
            Log("[OCR] Loi khoi dong: " & ex.Message)
        End Try
    End Sub
#End Region

#Region "Stat Reading - HP / Mana / EXP"
    ' =========================================================================
    '  LoL HUD color targets (1920x1080):
    '  HP   : xanh la dam  R=30..140  G=180..255  B=50..140
    '  Mana : xanh duong   R=30..100  G=100..180  B=180..255
    '  EXP  : xanh la nhat R=130..200 G=210..255  B=130..200  (gradient)
    '         hoac tim nhat tuy champion
    '  NOTE: LoL hay doi mau theo skin/effect, nen dung range rong hon VLTK
    ' =========================================================================

    Private Sub OnToggleActive(sender As Object, e As EventArgs)
        If _running Then
            _running = False
            tmrRead.Stop()
            tmrDetect.Stop()
            btnActive.Text      = "▶  ACTIVE"
            btnActive.BackColor = Color.FromArgb(20, 60, 20)
            btnActive.ForeColor = Color.FromArgb(80, 220, 80)
            Log("[||] Da dung doc stats + detect.")
        Else
            If cmbProcess.SelectedItem Is Nothing Then
                Log("[!!] Chua chon process LoL!") : Return
            End If
            _running = True
            tmrRead.Start()
            If chkDetectMinion.Checked OrElse chkDetectChamp.Checked OrElse chkDetectSkill.Checked Then
                Double.TryParse(txtThreshold.Text.Replace(",", "."),
                                Globalization.NumberStyles.Any,
                                Globalization.CultureInfo.InvariantCulture, _threshold)
                _templateDir = txtTemplateDir.Text.Trim()
                tmrDetect.Start()
            End If
            btnActive.Text      = "⏹  STOP"
            btnActive.BackColor = Color.FromArgb(70, 20, 20)
            btnActive.ForeColor = Color.FromArgb(255, 80, 80)
            Log("[>>] Bat dau doc stats + detect: " & cmbProcess.SelectedItem.ToString())
        End If
    End Sub

    Private Sub OnStatTick(sender As Object, e As EventArgs)
        If Not _running Then Return
        Dim rc As RECT = GetGameRect()
        Dim hpPct  As Integer = ReadBarPercent(rc, txtHpX,  txtHpY,  txtHpW,  txtHpH,  "hp")
        Dim mpPct  As Integer = ReadBarPercent(rc, txtMpX,  txtMpY,  txtMpW,  txtMpH,  "mp")
        Dim expPct As Integer = ReadBarPercent(rc, txtExpX, txtExpY, txtExpW, txtExpH, "exp")
        lblHpVal.Text  = hpPct  & "%"
        lblMpVal.Text  = mpPct  & "%"
        lblExpVal.Text = expPct & "%"
        pbHp.Value  = Math.Max(0, Math.Min(100, hpPct))
        pbMp.Value  = Math.Max(0, Math.Min(100, mpPct))
        pbExp.Value = Math.Max(0, Math.Min(100, expPct))
        Log(String.Format("[{0:HH:mm:ss}] HP={1}%  MP={2}%  EXP={3}%", DateTime.Now, hpPct, mpPct, expPct))
    End Sub

    ''' <summary>
    ''' Dem pixel thuoc mau cua thanh chi so, tra ve % so voi chieu rong.
    ''' LoL HUD 1920x1080:
    '''   HP  : R in [30,140]  G in [180,255]  B in [50,140]   (xanh la)
    '''   Mana: R in [20,100]  G in [80, 200]  B in [160,255]  (xanh duong)
    '''   EXP : R in [100,255] G in [160,255]  B in [0, 255]   (xanh tim nhat - lat wid range)
    ''' </summary>
    Private Function ReadBarPercent(rc As RECT,
                                     txX As TextBox, txY As TextBox,
                                     txW As TextBox, txH As TextBox,
                                     tag As String) As Integer
        Try
            Dim absX As Integer = rc.Left + ParseInt(txX.Text)
            Dim absY As Integer = rc.Top  + ParseInt(txY.Text)
            Dim w    As Integer = ParseInt(txW.Text)
            Dim h    As Integer = ParseInt(txH.Text)
            If w < 2 OrElse h < 2 Then Return 0
            Using bmp As Bitmap = CaptureRegion(absX, absY, w, h)
                Dim lit As Integer = 0
                Dim midY As Integer = bmp.Height \ 2
                ' Debug: log mau pixel giua thanh
                If tag = "hp" Then
                    Dim midC As Color = bmp.GetPixel(bmp.Width \ 2, midY)
                    Log(String.Format("[DBG-HP] absX={0} absY={1} w={2} h={3} | midPixel R={4} G={5} B={6}",
                                     absX, absY, w, h, midC.R, midC.G, midC.B))
                End If
                For px As Integer = 0 To bmp.Width - 1
                    Dim c As Color = bmp.GetPixel(px, midY)
                    Dim match As Boolean = False
                    Select Case tag
                        Case "hp"
                            ' LoL HP xanh la: G >> R va G >> B
                            ' Range rong hon de bat nhieu loai skin/hieu ung
                            match = (c.G > 120 AndAlso
                                     c.G > c.R + 40 AndAlso
                                     c.G > c.B + 20)
                        Case "mp"
                            ' Mana xanh duong: B >> R va B > G
                            match = (c.B > 120 AndAlso
                                     c.B > c.R + 30 AndAlso
                                     c.B > c.G + 20)
                        Case "exp"
                            ' EXP: mau xanh tim nhat - noi chung sag hon nen
                            ' Uu tien: R~G~B cao va khong phai den tuyet doi
                            match = (c.R > 30 AndAlso c.G > 30 AndAlso
                                     (c.R + c.G + c.B) > 100)
                    End Select
                    If match Then lit += 1
                Next
                Return CInt(lit * 100 / bmp.Width)
            End Using
        Catch ex As Exception
            Log("[Bar] Loi doc " & tag & ": " & ex.Message)
            Return 0
        End Try
    End Function
#End Region

#Region "OpenCV Detect - Minion / Champion / Skillshot"
    ''' <summary>
    ''' Chay tren tmrDetect (300ms).
    ''' 1. Chup vung game (khong tinh HUD: cat bottom 100px)
    ''' 2. Voi moi template PNG trong thu muc tuong ung, goi MatchTemplate
    ''' 3. Neu score >= threshold -> them vao lstDetect + ve khung
    ''' 4. Neu AutoAttack + co enemy -> click
    ''' </summary>
    Private Sub OnDetectTick(sender As Object, e As EventArgs)
        If Not _running Then Return
        Try
            Dim rc As RECT = GetGameRect()
            Dim winW As Integer = rc.Right  - rc.Left
            Dim winH As Integer = rc.Bottom - rc.Top
            If winW < 200 OrElse winH < 200 Then Return

            ' Chup toan man hinh game, tru HUD (100px duoi cung)
            Dim capH As Integer = winH - 120
            If capH < 100 Then Return
            Using bmpSrc As Bitmap = CaptureRegion(rc.Left, rc.Top, winW, capH)
                Dim results As New List(Of DetectResult)()

                ' --- Detect minion: tim vung mau xanh/do cua thanh HP minion ---
                If chkDetectMinion.Checked Then
                    Dim minionRes As List(Of DetectResult) = DetectMinionByColor(bmpSrc)
                    results.AddRange(minionRes)
                End If

                ' --- Template matching cho champion / skillshot ---
                If chkDetectChamp.Checked AndAlso Directory.Exists(_templateDir) Then
                    Dim champDir As String = Path.Combine(_templateDir, "champions")
                    If Directory.Exists(champDir) Then
                        For Each tplFile As String In Directory.GetFiles(champDir, "*.png")
                            Dim r As DetectResult = TemplateMatch(bmpSrc, tplFile, True)
                            If r IsNot Nothing Then results.Add(r)
                        Next
                    End If
                End If

                If chkDetectSkill.Checked AndAlso Directory.Exists(_templateDir) Then
                    Dim skillDir As String = Path.Combine(_templateDir, "skillshots")
                    If Directory.Exists(skillDir) Then
                        For Each tplFile As String In Directory.GetFiles(skillDir, "*.png")
                            Dim r As DetectResult = TemplateMatch(bmpSrc, tplFile, False)
                            If r IsNot Nothing Then results.Add(r)
                        Next
                    End If
                End If

                _lastDetected = results
                UpdateDetectUI(results, bmpSrc, rc)

                ' AutoAttack: click enemy champion sat nhat
                If chkAutoAttack.Checked Then
                    Dim enemy As DetectResult = FindNearestEnemy(results, winW \ 2, capH \ 2)
                    If enemy IsNot Nothing Then
                        Dim absX As Integer = rc.Left + enemy.X + enemy.W \ 2
                        Dim absY As Integer = rc.Top  + enemy.Y + enemy.H \ 2
                        DoClick(absX, absY, True)
                    End If
                End If

                ' AutoSkill Q khi co enemy gan
                If chkAutoSkill.Checked Then
                    Dim enemy As DetectResult = FindNearestEnemy(results, winW \ 2, capH \ 2)
                    If enemy IsNot Nothing Then
                        Dim dist As Double = Math.Sqrt(
                            (enemy.X + enemy.W \ 2 - winW \ 2) ^ 2 +
                            (enemy.Y + enemy.H \ 2 - capH \ 2) ^ 2)
                        ' Chi bam Q khi enemy trong 300px
                        If dist < 300 Then
                            DoKey(Keys.Q)
                        End If
                    End If
                End If
            End Using
        Catch ex As Exception
            Log("[Detect] Loi: " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Detect minion qua mau thanh HP phia tren minion:
    '''   - Minion xanh (ally) : thanh HP xanh la  G > 160
    '''   - Minion do  (enemy) : thanh HP do         R > 160, G < 80
    ''' Tim cac vung pixel theo hang ngang (scan y = 0..capH/2, doc hang)
    ''' </summary>
    Private Function DetectMinionByColor(bmp As Bitmap) As List(Of DetectResult)
        Dim result As New List(Of DetectResult)()
        Try
            ' Scan tung dong, tim run do hoac xanh la lien tuc
            Dim scanRows As Integer() = {50, 100, 150, 200, 250, 300, 350, 400, 450}
            For Each row As Integer In scanRows
                If row >= bmp.Height Then Continue For
                Dim runStart As Integer = -1
                Dim runType  As String  = ""
                For px As Integer = 0 To bmp.Width - 1
                    Dim c As Color = bmp.GetPixel(px, row)
                    Dim isAlly  As Boolean = (c.G > 150 AndAlso c.G > c.R * 2)
                    Dim isEnemy As Boolean = (c.R > 150 AndAlso c.G < 80 AndAlso c.B < 80)
                    Dim curType As String  = If(isAlly, "ally", If(isEnemy, "enemy", ""))

                    If curType <> "" AndAlso curType = runType Then
                        ' tiep tuc run
                    ElseIf curType <> "" Then
                        runStart = px : runType = curType
                    Else
                        If runStart >= 0 AndAlso (px - runStart) >= 20 AndAlso (px - runStart) <= 80 Then
                            Dim det As New DetectResult()
                            det.Label   = If(runType = "enemy", "Minion [Dich]", "Minion [Dong minh]")
                            det.X       = runStart
                            det.Y       = Math.Max(0, row - 30)
                            det.W       = px - runStart
                            det.H       = 36
                            det.Score   = 0.9
                            det.IsEnemy = (runType = "enemy")
                            result.Add(det)
                        End If
                        runStart = -1 : runType = ""
                    End If
                Next
            Next
        Catch : End Try
        Return result
    End Function

    ''' <summary>
    ''' Convert Bitmap sang OpenCvSharp Mat (BGR) khong can OpenCvSharp.Extensions package.
    ''' </summary>
    Private Shared Function BitmapToMat(bmp As Bitmap) As Mat
        Dim rect As New Rectangle(0, 0, bmp.Width, bmp.Height)
        Dim bmpData As BitmapData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Try
            Dim mat As New Mat(bmp.Height, bmp.Width, MatType.CV_8UC4)
            Dim srcPtr As IntPtr = bmpData.Scan0
            Dim dstPtr As IntPtr = mat.Data
            Dim stride As Integer = Math.Abs(bmpData.Stride)
            For y As Integer = 0 To bmp.Height - 1
                Dim srcRow As IntPtr = IntPtr.Add(srcPtr, y * bmpData.Stride)
                Dim dstRow As IntPtr = IntPtr.Add(dstPtr, y * mat.Step())
                System.Runtime.InteropServices.Marshal.Copy(
                    srcRow, New Byte(stride - 1) {}, 0, stride)
                ' Copy row by row
                Dim rowBytes(stride - 1) As Byte
                System.Runtime.InteropServices.Marshal.Copy(srcRow, rowBytes, 0, stride)
                System.Runtime.InteropServices.Marshal.Copy(rowBytes, 0, dstRow, stride)
            Next
            ' Convert BGRA -> BGR
            Dim bgrMat As New Mat()
            Cv2.CvtColor(mat, bgrMat, ColorConversionCodes.BGRA2BGR)
            mat.Dispose()
            Return bgrMat
        Finally
            bmp.UnlockBits(bmpData)
        End Try
    End Function

    ''' <summary>
    ''' Template matching voi OpenCV MatchTemplate.
    ''' tra ve DetectResult neu score >= _threshold, Nothing neu khong.
    ''' </summary>
    Private Function TemplateMatch(src As Bitmap, tplPath As String, isEnemy As Boolean) As DetectResult
        Try
            Using srcMat As Mat = BitmapToMat(src)
            Using tplMat As Mat = Cv2.ImRead(tplPath, ImreadModes.Color)
                If tplMat.Empty() Then Return Nothing
                If tplMat.Width > srcMat.Width OrElse tplMat.Height > srcMat.Height Then Return Nothing
                Using result As New Mat()
                    Cv2.MatchTemplate(srcMat, tplMat, result, TemplateMatchModes.CCoeffNormed)
                    Dim minVal As Double, maxVal As Double
                    Dim minLoc As OpenCvSharp.Point, maxLoc As OpenCvSharp.Point
                    Cv2.MinMaxLoc(result, minVal, maxVal, minLoc, maxLoc)
                    If maxVal >= _threshold Then
                        Dim det As New DetectResult()
                        det.Label   = Path.GetFileNameWithoutExtension(tplPath)
                        det.X       = maxLoc.X
                        det.Y       = maxLoc.Y
                        det.W       = tplMat.Width
                        det.H       = tplMat.Height
                        det.Score   = maxVal
                        det.IsEnemy = isEnemy
                        Return det
                    End If
                End Using
            End Using
            End Using
        Catch : End Try
        Return Nothing
    End Function

    Private Sub UpdateDetectUI(results As List(Of DetectResult), bmpSrc As Bitmap, rc As RECT)
        If lstDetect.InvokeRequired Then
            lstDetect.Invoke(Sub() UpdateDetectUI(results, bmpSrc, rc))
            Return
        End If
        lstDetect.Items.Clear()
        For Each r As DetectResult In results
            lstDetect.Items.Add(String.Format("[{0}]  ({1},{2})  W={3} H={4}  score={5:F3}",
                r.Label, r.X, r.Y, r.W, r.H, r.Score))
        Next
        ' Ve preview voi khung detect
        Try
            Dim preview As Bitmap = bmpSrc.Clone(New System.Drawing.Rectangle(0, 0, bmpSrc.Width, bmpSrc.Height), bmpSrc.PixelFormat)
            Using g As Graphics = Graphics.FromImage(preview)
                For Each r As DetectResult In results
                    Dim penClr As Color = If(r.IsEnemy, Color.FromArgb(255, 60, 60), Color.FromArgb(60, 255, 80))
                    Using pen As New Pen(penClr, 2)
                        g.DrawRectangle(pen, New System.Drawing.Rectangle(r.X, r.Y, r.W, r.H))
                    End Using
                    g.DrawString(r.Label, New Font("Arial", 7), Brushes.Yellow,
                                 New System.Drawing.PointF(r.X, Math.Max(0, r.Y - 10)))
                Next
            End Using
            If picPreview.Image IsNot Nothing Then picPreview.Image.Dispose()
            picPreview.Image = preview
        Catch : End Try
    End Sub

    Private Shared Function FindNearestEnemy(results As List(Of DetectResult),
                                              centerX As Integer, centerY As Integer) As DetectResult
        Dim best As DetectResult = Nothing
        Dim bestDist As Double = Double.MaxValue
        For Each r As DetectResult In results
            If Not r.IsEnemy Then Continue For
            Dim cx As Integer = r.X + r.W \ 2
            Dim cy As Integer = r.Y + r.H \ 2
            Dim d As Double = Math.Sqrt((cx - centerX) ^ 2 + (cy - centerY) ^ 2)
            If d < bestDist Then bestDist = d : best = r
        Next
        Return best
    End Function
#End Region

#Region "Input Injection"
    ''' <summary>Click chuot - chon che do theo _inputMode</summary>
    Private Sub DoClick(absX As Integer, absY As Integer, leftBtn As Boolean)
        Dim hWnd As IntPtr = GetGameHwnd()
        Select Case _inputMode
            Case InputMode.RealMouse
                ' Chi dung SetCursorPos + mouse_event o mode RealMouse
                ' (chiem chuot that - chi dung khi khong can chay nen)
                SetCursorPos(absX, absY)
                If leftBtn Then
                    mouse_event(MOUSEEVENTF_LEFTDOWN,  absX, absY, 0, IntPtr.Zero)
                    Thread.Sleep(25)
                    mouse_event(MOUSEEVENTF_LEFTUP,    absX, absY, 0, IntPtr.Zero)
                Else
                    mouse_event(MOUSEEVENTF_RIGHTDOWN, absX, absY, 0, IntPtr.Zero)
                    Thread.Sleep(25)
                    mouse_event(MOUSEEVENTF_RIGHTUP,   absX, absY, 0, IntPtr.Zero)
                End If

            Case InputMode.PostMsg
                If hWnd = IntPtr.Zero Then Return
                Dim rcP As RECT = GetGameRect()
                Dim relXP As Integer = absX - rcP.Left
                Dim relYP As Integer = absY - rcP.Top
                Dim lParamP As IntPtr = New IntPtr((relYP << 16) Or (relXP And &HFFFF))
                Dim msgDown As UInteger = If(leftBtn, WM_LBUTTONDOWN, WM_RBUTTONDOWN)
                Dim msgUp   As UInteger = If(leftBtn, &H202UI, &H205UI)   ' WM_LBUTTONUP / WM_RBUTTONUP
                PostMessage(hWnd, msgDown, New IntPtr(1), lParamP)
                PostMessage(hWnd, msgUp,   New IntPtr(0), lParamP)
                ' Khong Sleep - khong chiem chuot/ban phim that

            Case InputMode.SendMsg
                If hWnd = IntPtr.Zero Then Return
                Dim rcS As RECT = GetGameRect()
                Dim relXS As Integer = absX - rcS.Left
                Dim relYS As Integer = absY - rcS.Top
                Dim lParamS As IntPtr = New IntPtr((relYS << 16) Or (relXS And &HFFFF))
                Dim msgDn As UInteger = If(leftBtn, WM_LBUTTONDOWN, WM_RBUTTONDOWN)
                Dim msgUp2 As UInteger = If(leftBtn, &H202UI, &H205UI)
                SendMessage(hWnd, msgDn,  New IntPtr(1), lParamS)
                SendMessage(hWnd, msgUp2, New IntPtr(0), lParamS)
        End Select
    End Sub

    ''' <summary>Bam phim - chon che do theo _inputMode</summary>
    Private Sub DoKey(key As Keys)
        Dim hWnd As IntPtr = GetGameHwnd()
        Select Case _inputMode
            Case InputMode.RealMouse
                ' Chi dung keybd_event o mode RealMouse (chiem ban phim that)
                keybd_event(CByte(key), 0, 0, IntPtr.Zero)
                Thread.Sleep(20)
                keybd_event(CByte(key), 0, KEYEVENTF_KEYUP, IntPtr.Zero)

            Case InputMode.PostMsg
                If hWnd = IntPtr.Zero Then Return
                ' PostMessage khong chiem ban phim that, khong can Sleep
                PostMessage(hWnd, WM_KEYDOWN, New IntPtr(CInt(key)), IntPtr.Zero)
                PostMessage(hWnd, WM_KEYUP,   New IntPtr(CInt(key)), IntPtr.Zero)

            Case InputMode.SendMsg
                If hWnd = IntPtr.Zero Then Return
                SendMessage(hWnd, WM_KEYDOWN, New IntPtr(CInt(key)), IntPtr.Zero)
                SendMessage(hWnd, WM_KEYUP,   New IntPtr(CInt(key)), IntPtr.Zero)
        End Select
    End Sub
#End Region

#Region "Record"
    Private Sub OnStartRecord(sender As Object, e As EventArgs)
        If _recording Then Return
        _currentSession             = New ReplayFile()
        _currentSession.GameProcess = If(cmbProcess.SelectedItem IsNot Nothing,
                                         cmbProcess.SelectedItem.ToString(), "")
        _currentSession.MapName     = If(cmbMapProfile.Text.Trim() = "",
                                         "SummonersRift", cmbMapProfile.Text.Trim())
        _currentSession.Resolution  = String.Format("{0}x{1}", _detectedWinW, _detectedWinH)
        _recordStartMs              = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        _lastActionMs               = _recordStartMs
        _recording = True

        If chkRecordMouse.Checked OrElse chkRecordKeys.Checked Then
            InstallHooks(chkRecordMouse.Checked, chkRecordKeys.Checked)
        End If

        btnRecord.Enabled     = False
        btnStopRecord.Enabled = True
        lblRecordStatus.Text      = "Dang ghi...  (F12 de dung nhanh)"
        lblRecordStatus.ForeColor = Color.FromArgb(255, 60, 60)
        UpdateActionList()
        Log("[REC] Bat dau ghi. Mouse=" & chkRecordMouse.Checked & "  Keys=" & chkRecordKeys.Checked)
    End Sub

    Private Sub OnStopRecord(sender As Object, e As EventArgs)
        If Not _recording Then Return
        _recording = False
        RemoveHooks()
        btnRecord.Enabled     = True
        btnStopRecord.Enabled = False
        lblRecordStatus.Text = String.Format("Da ghi {0} actions. ({1} ms)",
            _currentSession.Actions.Count,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _recordStartMs)
        lblRecordStatus.ForeColor = Color.FromArgb(80, 200, 120)
        UpdateActionList()
        Log("[REC] Dung ghi. Tong: " & _currentSession.Actions.Count & " actions.")
    End Sub

    Private Sub AddAction(a As RecordedAction)
        Dim now As Long = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        a.Timestamp  = now - _recordStartMs
        a.DelayMs    = now - _lastActionMs
        _lastActionMs = now
        _currentSession.Actions.Add(a)
        If lstActions.InvokeRequired Then
            lstActions.Invoke(Sub() UpdateActionList())
        Else
            UpdateActionList()
        End If
    End Sub

    Private Function ScreenToGame(x As Integer, y As Integer) As System.Drawing.Point
        If Not chkRelative.Checked Then Return New System.Drawing.Point(x, y)
        Dim rc As RECT = GetGameRect()
        Return New System.Drawing.Point(x - rc.Left, y - rc.Top)
    End Function
#End Region

#Region "Hooks"
    Private Sub InstallHooks(mouse As Boolean, keys As Boolean)
        Using curProc As Process = Process.GetCurrentProcess()
            Using curMod As ProcessModule = curProc.MainModule
                Dim hMod As IntPtr = GetModuleHandle(curMod.ModuleName)
                If mouse Then
                    _mouseProc = AddressOf MouseHookCB
                    _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0)
                End If
                If keys Then
                    _keyProc         = AddressOf KeyHookCB
                    _keyboardHook    = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, hMod, 0)
                End If
            End Using
        End Using
    End Sub

    Private Sub RemoveHooks()
        If _mouseHook    <> IntPtr.Zero Then UnhookWindowsHookEx(_mouseHook)    : _mouseHook    = IntPtr.Zero
        If _keyboardHook <> IntPtr.Zero Then UnhookWindowsHookEx(_keyboardHook) : _keyboardHook = IntPtr.Zero
    End Sub

    Private Function MouseHookCB(nCode As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        If nCode >= 0 AndAlso _recording Then
            Dim ms As MSLLHOOKSTRUCT = Marshal.PtrToStructure(Of MSLLHOOKSTRUCT)(lParam)
            Dim gpt As System.Drawing.Point = ScreenToGame(ms.pt.X, ms.pt.Y)
            Select Case wParam.ToInt32()
                Case &H200   ' WM_MOUSEMOVE
                    If Math.Abs(gpt.X - _lastMousePt.X) > MOUSE_MOVE_THRESHOLD OrElse
                       Math.Abs(gpt.Y - _lastMousePt.Y) > MOUSE_MOVE_THRESHOLD Then
                        _lastMousePt = gpt
                        AddAction(New RecordedAction() With {.Type = ActionType.MouseMove, .X = gpt.X, .Y = gpt.Y})
                    End If
                Case &H201   ' WM_LBUTTONDOWN
                    AddAction(New RecordedAction() With {.Type = ActionType.MouseLeftClick,  .X = gpt.X, .Y = gpt.Y})
                Case &H204   ' WM_RBUTTONDOWN
                    AddAction(New RecordedAction() With {.Type = ActionType.MouseRightClick, .X = gpt.X, .Y = gpt.Y})
            End Select
        End If
        Return CallNextHookEx(_mouseHook, nCode, wParam, lParam)
    End Function

    Private Function KeyHookCB(nCode As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
        If nCode >= 0 AndAlso _recording Then
            Dim kb As KBDLLHOOKSTRUCT = Marshal.PtrToStructure(Of KBDLLHOOKSTRUCT)(lParam)
            If wParam.ToInt32() = 256 Then   ' WM_KEYDOWN only
                Dim vk As Keys = CType(kb.vkCode, Keys)
                If vk = Keys.F12 Then
                    Me.BeginInvoke(Sub() OnStopRecord(Nothing, Nothing))
                Else
                    ' Phan biet skill LoL (Q W E R D F 1-7)
                    Dim aType As ActionType = ActionType.KeyPress
                    If vk = Keys.Q OrElse vk = Keys.W OrElse vk = Keys.E OrElse
                       vk = Keys.R OrElse vk = Keys.D OrElse vk = Keys.F Then
                        aType = ActionType.UseSkill
                    End If
                    Dim pt As New POINT()
                    GetCursorPos(pt)
                    Dim gpt As System.Drawing.Point = ScreenToGame(pt.X, pt.Y)
                    AddAction(New RecordedAction() With {
                        .Type    = aType,
                        .KeyCode = CInt(kb.vkCode),
                        .KeyName = vk.ToString(),
                        .X       = gpt.X,
                        .Y       = gpt.Y})
                End If
            End If
        End If
        Return CallNextHookEx(_keyboardHook, nCode, wParam, lParam)
    End Function
#End Region

#Region "Replay"
    Private Sub OnStartReplay(sender As Object, e As EventArgs)
        If _replaying Then Return
        If _currentSession.Actions.Count = 0 Then Log("[!!] Khong co action nao.") : Return
        Double.TryParse(txtReplaySpeed.Text.Replace(",", "."),
                        Globalization.NumberStyles.Any,
                        Globalization.CultureInfo.InvariantCulture, _replaySpeed)
        If _replaySpeed <= 0 Then _replaySpeed = 1.0
        _currentSession.LoopCount = If(chkLoopInfinite.Checked, -1, CInt(nudLoopCount.Value))
        _replayIndex    = 0 : _replayLoop = 0
        _replaying      = True
        btnReplay.Enabled     = False
        btnStopReplay.Enabled = True
        lblReplayStatus.Text  = String.Format("Replay bat dau... x{0:F1}  ({1} vong)",
            _replaySpeed, If(_currentSession.LoopCount = -1, "∞", _currentSession.LoopCount.ToString()))
        lblReplayStatus.ForeColor = Color.FromArgb(60, 180, 255)
        Log(String.Format("[PLAY] {0} actions x{1:F1}  map={2}", _currentSession.Actions.Count,
                          _replaySpeed, _currentSession.MapName))

        ' Chay tren background thread de UI khong bi block / lag
        _replayThread = New Thread(AddressOf ReplayWorker)
        _replayThread.IsBackground = True
        _replayThread.Name = "ReplayWorker"
        _replayThread.Start()
    End Sub

    Private Sub OnStopReplay(sender As Object, e As EventArgs)
        _replaying = False
        ' tmrReplay khong con dung - thread worker tu thoat khi _replaying = False
        If Me.InvokeRequired Then
            Me.Invoke(Sub()
                          btnReplay.Enabled     = True
                          btnStopReplay.Enabled = False
                          lblReplayStatus.Text      = "Da dung replay."
                          lblReplayStatus.ForeColor = Color.FromArgb(120, 120, 160)
                      End Sub)
        Else
            btnReplay.Enabled     = True
            btnStopReplay.Enabled = False
            lblReplayStatus.Text      = "Da dung replay."
            lblReplayStatus.ForeColor = Color.FromArgb(120, 120, 160)
        End If
        Log("[PLAY] Dung replay.")
    End Sub

    ''' <summary>
    ''' Worker chay tren background thread.
    ''' Dung Thread.Sleep thay vi timer - khong chiem UI thread, khong gay lag.
    ''' </summary>
    Private Sub ReplayWorker()
        Do While _replaying
            If _currentSession.Actions.Count = 0 Then Exit Do

            If _replayIndex >= _currentSession.Actions.Count Then
                _replayLoop += 1
                If _currentSession.LoopCount <> -1 AndAlso _replayLoop >= _currentSession.LoopCount Then
                    Log(String.Format("[PLAY] Hoan thanh {0} vong.", _replayLoop))
                    Exit Do
                End If
                _replayIndex = 0
            End If

            Dim a As RecordedAction = _currentSession.Actions(_replayIndex)

            ' Delay truoc khi thuc hien action (theo thoi gian goc, co tinh speed)
            Dim delayMs As Long = CLng(a.DelayMs / _replaySpeed)
            If delayMs < 10 Then delayMs = 10
            Thread.Sleep(CInt(Math.Min(delayMs, 5000)))   ' max 5s de tranh treo

            If Not _replaying Then Exit Do

            ' Thuc hien action tu background thread (PostMsg/SendMsg an toan)
            ' RealMouse can chay tren STA thread - dung Invoke
            If _inputMode = InputMode.RealMouse Then
                Me.Invoke(Sub() ExecuteAction(a))
            Else
                ExecuteAction(a)
            End If

            ' Cap nhat UI status
            Dim idx As Integer = _replayIndex
            Dim total As Integer = _currentSession.Actions.Count
            Dim lp As Integer = _replayLoop
            Me.BeginInvoke(Sub()
                               lblReplayStatus.Text = String.Format("Action {0}/{1}  [{2}]  vong {3}",
                                   idx + 1, total, a.Type.ToString(), lp + 1)
                           End Sub)

            _replayIndex += 1
        Loop

        If _replaying Then
            OnStopReplay(Nothing, Nothing)
        End If
    End Sub

    Private Sub ExecuteAction(a As RecordedAction)
        Dim rc As RECT = GetGameRect()
        Dim absX As Integer = If(chkRelative.Checked, rc.Left + a.X, a.X)
        Dim absY As Integer = If(chkRelative.Checked, rc.Top  + a.Y, a.Y)
        Select Case a.Type
            Case ActionType.MouseMove
                ' Chi SetCursorPos o mode RealMouse - PostMsg/SendMsg khong chiem chuot that
                If _inputMode = InputMode.RealMouse Then
                    SetCursorPos(absX, absY)
                End If
                ' PostMsg/SendMsg: WM_MOUSEMOVE de game nhan vi tri chuot ao
                If _inputMode = InputMode.PostMsg OrElse _inputMode = InputMode.SendMsg Then
                    Dim hWnd As IntPtr = GetGameHwnd()
                    If hWnd <> IntPtr.Zero Then
                        Dim relX As Integer = absX - rc.Left
                        Dim relY As Integer = absY - rc.Top
                        Dim lp As IntPtr = New IntPtr((relY << 16) Or (relX And &HFFFF))
                        If _inputMode = InputMode.PostMsg Then
                            PostMessage(hWnd, &H200UI, IntPtr.Zero, lp)   ' WM_MOUSEMOVE
                        Else
                            SendMessage(hWnd, &H200UI, IntPtr.Zero, lp)
                        End If
                    End If
                End If
            Case ActionType.MouseLeftClick
                DoClick(absX, absY, True)
            Case ActionType.MouseRightClick
                DoClick(absX, absY, False)
            Case ActionType.KeyPress, ActionType.UseSkill
                DoKey(CType(a.KeyCode, Keys))
            Case ActionType.Delay
                ' xu ly qua _replayDelay, khong sleep
        End Select
    End Sub
#End Region

#Region "Action List Edits"
    Private Sub OnRemoveAction(sender As Object, e As EventArgs)
        Dim idx As Integer = lstActions.SelectedIndex
        If idx < 0 OrElse idx >= _currentSession.Actions.Count Then Return
        _currentSession.Actions.RemoveAt(idx)
        UpdateActionList()
    End Sub

    Private Sub OnClearAll(sender As Object, e As EventArgs)
        If MessageBox.Show("Xoa tat ca action?", "Xac nhan",
                           MessageBoxButtons.YesNo) = DialogResult.Yes Then
            _currentSession.Actions.Clear()
            UpdateActionList()
            Log("[REC] Da xoa tat ca actions.")
        End If
    End Sub

    Private Sub OnAddManualDelay(sender As Object, e As EventArgs)
        Dim ms As Long = 500
        Long.TryParse(txtAddDelayMs.Text.Trim(), ms)
        Dim a As New RecordedAction()
        a.Type    = ActionType.Delay
        a.DelayMs = ms
        a.Timestamp = If(_currentSession.Actions.Count > 0,
                         _currentSession.Actions(_currentSession.Actions.Count - 1).Timestamp + ms, ms)
        _currentSession.Actions.Add(a)
        UpdateActionList()
    End Sub
#End Region

#Region "Pick Region Overlay"
    Private _pickOverlay As Form = Nothing

    Private Sub StartPick(mode As String)
        Log(String.Format("[Pick] Keo chon vung {0}...", mode.ToUpper()))
        _pickOverlay = New Form()
        _pickOverlay.FormBorderStyle = FormBorderStyle.None
        _pickOverlay.WindowState     = FormWindowState.Maximized
        _pickOverlay.BackColor       = Color.Black
        _pickOverlay.Opacity         = 0.3
        _pickOverlay.TopMost         = True
        _pickOverlay.Cursor          = Cursors.Cross
        _pickOverlay.ShowInTaskbar   = False

        Dim startPt  As System.Drawing.Point    = System.Drawing.Point.Empty
        Dim dragging As Boolean                 = False
        Dim selRect  As System.Drawing.Rectangle = System.Drawing.Rectangle.Empty

        AddHandler _pickOverlay.MouseDown, Sub(s As Object, ev As MouseEventArgs)
                                               startPt = ev.Location : dragging = True
                                           End Sub
        AddHandler _pickOverlay.MouseMove, Sub(s As Object, ev As MouseEventArgs)
                                               If Not dragging Then Return
                                               selRect = New System.Drawing.Rectangle(
                                                   Math.Min(startPt.X, ev.X), Math.Min(startPt.Y, ev.Y),
                                                   Math.Abs(ev.X - startPt.X), Math.Abs(ev.Y - startPt.Y))
                                               _pickOverlay.Invalidate()
                                           End Sub
        AddHandler _pickOverlay.Paint, Sub(s As Object, ev As PaintEventArgs)
                                           If selRect.Width > 0 Then
                                               Using pen As New Pen(Color.FromArgb(60, 180, 255), 2)
                                                   ev.Graphics.DrawRectangle(pen, selRect)
                                               End Using
                                           End If
                                       End Sub
        AddHandler _pickOverlay.MouseUp, Sub(s As Object, ev As MouseEventArgs)
                                             dragging = False
                                             selRect  = New System.Drawing.Rectangle(
                                                 Math.Min(startPt.X, ev.X), Math.Min(startPt.Y, ev.Y),
                                                 Math.Abs(ev.X - startPt.X), Math.Abs(ev.Y - startPt.Y))
                                             ApplyPickResult(mode, selRect)
                                             _pickOverlay.Close()
                                         End Sub
        AddHandler _pickOverlay.KeyDown, Sub(s As Object, ev As KeyEventArgs)
                                             If ev.KeyCode = Keys.Escape Then _pickOverlay.Close()
                                         End Sub
        _pickOverlay.Show()
    End Sub

    Private Sub ApplyPickResult(mode As String, r As System.Drawing.Rectangle)
        Dim rc As RECT = GetGameRect()
        Dim relX As Integer = r.X - rc.Left
        Dim relY As Integer = r.Y - rc.Top
        Dim setBoxes As Action(Of TextBox, TextBox, TextBox, TextBox) =
            Sub(tx As TextBox, ty As TextBox, tw As TextBox, th As TextBox)
                tx.Text = relX.ToString() : ty.Text = relY.ToString()
                tw.Text = r.Width.ToString() : th.Text = r.Height.ToString()
            End Sub
        Select Case mode
            Case "hp"  : setBoxes(txtHpX,  txtHpY,  txtHpW,  txtHpH)
            Case "mp"  : setBoxes(txtMpX,  txtMpY,  txtMpW,  txtMpH)
            Case "exp" : setBoxes(txtExpX, txtExpY, txtExpW, txtExpH)
        End Select
        Log(String.Format("[Pick] {0}: screen=({1},{2}) -> rel=({3},{4}) W={5} H={6}",
            mode.ToUpper(), r.X, r.Y, relX, relY, r.Width, r.Height))
    End Sub
#End Region

#Region "Bitmap Helpers"
    Private Shared Function CaptureRegion(x As Integer, y As Integer, w As Integer, h As Integer) As Bitmap
        If w < 1 Then w = 1
        If h < 1 Then h = 1
        Dim bmp As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.CopyFromScreen(x, y, 0, 0, New System.Drawing.Size(w, h))
        End Using
        Return bmp
    End Function
#End Region

#Region "JSON Save / Load"
    Private Sub OnSaveJson(sender As Object, e As EventArgs)
        Dim mapPart  As String = _currentSession.MapName.Replace(" ", "_")
        Dim filename As String = txtJsonPath.Text.Trim()
        If String.IsNullOrEmpty(filename) Then filename = String.Format("replay_lol_{0}.json", mapPart)
        If Not filename.EndsWith(".json") Then filename &= ".json"
        Dim fullPath As String = Path.Combine(_profilesDir, Path.GetFileName(filename))
        Try
            Dim json As String = SerializeToJson(_currentSession)
            File.WriteAllText(fullPath, json, Encoding.UTF8)
            Log("[JSON] Da luu: " & fullPath)
            LoadProfileList()
        Catch ex As Exception
            Log("[!!] Luu JSON loi: " & ex.Message)
        End Try
    End Sub

    Private Sub OnLoadJson(sender As Object, e As EventArgs)
        Dim filename As String = txtJsonPath.Text.Trim()
        If String.IsNullOrEmpty(filename) Then filename = "replay_lol.json"
        If Not filename.EndsWith(".json") Then filename &= ".json"
        Dim fullPath As String = Path.Combine(_profilesDir, Path.GetFileName(filename))
        If Not File.Exists(fullPath) Then Log("[!!] Khong tim thay: " & fullPath) : Return
        Try
            Dim json As String = File.ReadAllText(fullPath, Encoding.UTF8)
            _currentSession = DeserializeFromJson(json)
            UpdateActionList()
            nudLoopCount.Value = Math.Max(1, Math.Min(9999, _currentSession.LoopCount))
            If _currentSession.MapName <> "" Then cmbMapProfile.Text = _currentSession.MapName
            Log(String.Format("[JSON] Da tai: {0}  ({1} actions)  map={2}",
                filename, _currentSession.Actions.Count, _currentSession.MapName))
        Catch ex As Exception
            Log("[!!] Tai JSON loi: " & ex.Message)
        End Try
    End Sub

    Private Sub OnProfileSelected(sender As Object, e As EventArgs)
        If cmbProfiles.SelectedItem Is Nothing Then Return
        txtJsonPath.Text = cmbProfiles.SelectedItem.ToString()
    End Sub

    Private Sub OnDeleteProfile(sender As Object, e As EventArgs)
        If cmbProfiles.SelectedItem Is Nothing Then Return
        Dim fn As String = cmbProfiles.SelectedItem.ToString()
        If MessageBox.Show("Xoa file: " & fn & "?", "Xac nhan",
                           MessageBoxButtons.YesNo) = DialogResult.Yes Then
            Dim fullPath As String = Path.Combine(_profilesDir, fn)
            If File.Exists(fullPath) Then File.Delete(fullPath)
            LoadProfileList()
            Log("[JSON] Da xoa: " & fn)
        End If
    End Sub

    Private Sub LoadProfileList()
        cmbProfiles.Items.Clear()
        If Not Directory.Exists(_profilesDir) Then Return
        For Each f As String In Directory.GetFiles(_profilesDir, "*.json")
            cmbProfiles.Items.Add(Path.GetFileName(f))
        Next
        If cmbProfiles.Items.Count > 0 Then cmbProfiles.SelectedIndex = 0
    End Sub

    ' ====== JSON thu cong - khong dung Newtonsoft ======
    Private Shared Function SerializeToJson(rf As ReplayFile) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("{")
        sb.AppendLine(String.Format("  ""name"": {0},",        JsonStr(rf.Name)))
        sb.AppendLine(String.Format("  ""gameProcess"": {0},", JsonStr(rf.GameProcess)))
        sb.AppendLine(String.Format("  ""mapName"": {0},",     JsonStr(rf.MapName)))
        sb.AppendLine(String.Format("  ""createdAt"": {0},",   JsonStr(rf.CreatedAt)))
        sb.AppendLine(String.Format("  ""resolution"": {0},",  JsonStr(rf.Resolution)))
        sb.AppendLine(String.Format("  ""loopCount"": {0},",   rf.LoopCount))
        sb.AppendLine("  ""actions"": [")
        For i As Integer = 0 To rf.Actions.Count - 1
            Dim a As RecordedAction = rf.Actions(i)
            Dim comma As String = If(i < rf.Actions.Count - 1, ",", "")
            sb.AppendLine("    {")
            sb.AppendLine(String.Format("      ""type"": {0},",      JsonStr(a.Type.ToString())))
            sb.AppendLine(String.Format("      ""x"": {0},",         a.X))
            sb.AppendLine(String.Format("      ""y"": {0},",         a.Y))
            sb.AppendLine(String.Format("      ""keyCode"": {0},",   a.KeyCode))
            sb.AppendLine(String.Format("      ""keyName"": {0},",   JsonStr(If(a.KeyName, ""))))
            sb.AppendLine(String.Format("      ""delayMs"": {0},",   a.DelayMs))
            sb.AppendLine(String.Format("      ""timestamp"": {0},", a.Timestamp))
            sb.AppendLine(String.Format("      ""comment"": {0}",    JsonStr(If(a.Comment, ""))))
            sb.AppendLine("    }" & comma)
        Next
        sb.AppendLine("  ]")
        sb.AppendLine("}")
        Return sb.ToString()
    End Function

    Private Shared Function JsonStr(s As String) As String
        If s Is Nothing Then Return "null"
        Return """" & s.Replace("\", "\\").Replace("""", "\""").
               Replace(Chr(13), "\r").Replace(Chr(10), "\n").Replace(Chr(9), "\t") & """"
    End Function

    Private Shared Function DeserializeFromJson(json As String) As ReplayFile
        Dim rf As New ReplayFile()
        rf.Actions = New List(Of RecordedAction)()
        rf.Name        = JsonGetStr(json, "name")
        rf.GameProcess = JsonGetStr(json, "gameProcess")
        rf.MapName     = JsonGetStr(json, "mapName")
        rf.CreatedAt   = JsonGetStr(json, "createdAt")
        rf.Resolution  = JsonGetStr(json, "resolution")
        Dim lc As Integer = 1
        Integer.TryParse(JsonGetVal(json, "loopCount"), lc)
        rf.LoopCount = lc

        Dim startArr As Integer = json.IndexOf("""actions""")
        If startArr < 0 Then Return rf
        Dim arrStart As Integer = json.IndexOf("[", startArr)
        Dim arrEnd   As Integer = json.LastIndexOf("]")
        If arrStart < 0 OrElse arrEnd <= arrStart Then Return rf
        Dim arrContent As String = json.Substring(arrStart + 1, arrEnd - arrStart - 1)

        Dim depth As Integer = 0 : Dim objStart As Integer = -1
        For i As Integer = 0 To arrContent.Length - 1
            Dim ch As Char = arrContent(i)
            If ch = "{"c Then
                If depth = 0 Then objStart = i
                depth += 1
            ElseIf ch = "}"c Then
                depth -= 1
                If depth = 0 AndAlso objStart >= 0 Then
                    Dim objJson As String = arrContent.Substring(objStart, i - objStart + 1)
                    Dim a As New RecordedAction()
                    Try
                        a.Type = CType([Enum].Parse(GetType(ActionType), JsonGetStr(objJson, "type"), True), ActionType)
                    Catch
                        a.Type = ActionType.Delay
                    End Try
                    Integer.TryParse(JsonGetVal(objJson, "x"),       a.X)
                    Integer.TryParse(JsonGetVal(objJson, "y"),       a.Y)
                    Integer.TryParse(JsonGetVal(objJson, "keyCode"), a.KeyCode)
                    a.KeyName = JsonGetStr(objJson, "keyName")
                    Long.TryParse(JsonGetVal(objJson, "delayMs"),    a.DelayMs)
                    Long.TryParse(JsonGetVal(objJson, "timestamp"),  a.Timestamp)
                    a.Comment = JsonGetStr(objJson, "comment")
                    rf.Actions.Add(a)
                    objStart = -1
                End If
            End If
        Next
        Return rf
    End Function

    Private Shared Function JsonGetStr(json As String, key As String) As String
        Dim pattern As String = """" & key & """:"
        Dim idx As Integer = json.IndexOf(pattern)
        If idx < 0 Then Return ""
        Dim vs As Integer = json.IndexOf("""", idx + pattern.Length)
        If vs < 0 Then Return ""
        vs += 1
        Dim ve As Integer = vs
        Do While ve < json.Length
            If json(ve) = """"c AndAlso (ve = 0 OrElse json(ve - 1) <> "\"c) Then Exit Do
            ve += 1
        Loop
        Return json.Substring(vs, ve - vs).Replace("\""", """").Replace("\\", "\").
               Replace("\n", Chr(10)).Replace("\r", Chr(13))
    End Function

    Private Shared Function JsonGetVal(json As String, key As String) As String
        Dim pattern As String = """" & key & """:"
        Dim idx As Integer = json.IndexOf(pattern)
        If idx < 0 Then Return ""
        Dim vs As Integer = idx + pattern.Length
        Do While vs < json.Length AndAlso json(vs) = " "c : vs += 1 : Loop
        Dim ve As Integer = vs
        Do While ve < json.Length
            If json(ve) = ","c OrElse json(ve) = "}"c OrElse json(ve) = Chr(13) OrElse json(ve) = Chr(10) Then Exit Do
            ve += 1
        Loop
        Return json.Substring(vs, ve - vs).Trim()
    End Function
#End Region

#Region "Browse Templates"
    Private Sub OnBrowseTemplates(sender As Object, e As EventArgs)
        Using dlg As New FolderBrowserDialog()
            dlg.Description         = "Chon thu muc chua template PNG (champions/, skillshots/, ...)"
            dlg.SelectedPath        = _templateDir
            dlg.ShowNewFolderButton = True
            If dlg.ShowDialog() = DialogResult.OK Then
                _templateDir          = dlg.SelectedPath
                txtTemplateDir.Text   = _templateDir
                Log("[Template] Thu muc: " & _templateDir)
            End If
        End Using
    End Sub
#End Region

#Region "Helpers"
    Private Function ParseInt(s As String) As Integer
        Dim v As Integer = 0
        Integer.TryParse(s.Trim(), v)
        Return v
    End Function

    Private Sub Log(msg As String)
        If txtLog.InvokeRequired Then txtLog.Invoke(Sub() Log(msg)) : Return
        txtLog.Text = String.Format("[{0:HH:mm:ss}] {1}", DateTime.Now, msg)
    End Sub
#End Region

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        _replaying = False   ' Bao thread worker dung
        RemoveHooks()
        tmrRead.Stop() : tmrDetect.Stop()
        ' tmrReplay khong con dung - chay tren background thread
        If _replayThread IsNot Nothing AndAlso _replayThread.IsAlive Then
            _replayThread.Join(500)   ' cho toi da 500ms
        End If
        If _ocrEngine IsNot Nothing Then _ocrEngine.Dispose()
        If picPreview.Image IsNot Nothing Then picPreview.Image.Dispose()
        MyBase.OnFormClosing(e)
    End Sub
End Class

Module Program
    <STAThread>
    Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.Run(New LoLBot())
    End Sub
End Module
