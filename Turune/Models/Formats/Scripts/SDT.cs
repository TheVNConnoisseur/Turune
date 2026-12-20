using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal class SDT
{
    internal class SDTScheme
    {
        public uint Opcodes_Offset { get; set; }
        public uint Unknown1_Count { get; set; }
        public uint Unknown2_Count { get; set; }
        public uint Label_Count { get; set; }
        public uint SDTKey_Offset { get; set; }
        public List<SDT_Label> SDT_Labels { get; set; } = [];   //There must be Label_Count amount
        public byte[] SDTKey { get; set; } = [];    //While the SDT key can be anywhere, the developers just put it after the list of labels (if it exists)
        public List<SDT_Opcode> Opcodes { get; set; } = [];
    }

    /// <summary>
    /// For the jump labels, the game keeps a list of each possible label, and then
    /// next to it the offset relative to the opcode region.
    /// </summary>
    internal class SDT_Label
    {
        public string Name { get; set; } = "";  //Indicates the name of the label itself
        public int Offset { get; set; }        //Offset relative to the opcode region where the label itself is located
    }

    /// <summary>
    /// Each of the opcodes requires certain parameters, and to avoid having to create
    /// one type of class per opcode, it's better to just accept each parameters as a string.
    /// </summary>
    internal class SDT_Opcode
    {
        public string Name { get; set; } = "";
        public List<string> Parameters { get; set; } = [];
    }

    public SDTScheme SdtScheme { get; private set; } = new SDTScheme();

    /// <summary>
    /// Function that obtains all of the metadata that holds a SDT file.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="encoding">Indicates in what encoding should all byte arrays that contain a string be parsed with.</param>
    public void ParseSDT(byte[] inputFile, Encoding encoding)
    {
        int currentOffset = 0;

        //Reading the values from the header
        SdtScheme.Opcodes_Offset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));
        currentOffset += 4;

        SdtScheme.Unknown1_Count = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));
        currentOffset += 4;

        SdtScheme.Unknown2_Count = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));
        currentOffset += 4;

        SdtScheme.Label_Count = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));
        currentOffset += 4;

        SdtScheme.SDTKey_Offset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));
        currentOffset += 4;

        if (SdtScheme.Label_Count > 0)
        {
            for (int i = 0; i < SdtScheme.Label_Count; i++)
            {
                string sdt_Name = GetEncryptedString(inputFile, ref currentOffset, encoding);
                int sdt_Offset = BinaryPrimitives.ReadInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));
                currentOffset += 4; //Skipping the offset bytes
                SDT_Label sdt_label = new()
                {
                    Name = sdt_Name,
                    Offset = sdt_Offset
                };
                SdtScheme.SDT_Labels.Add(sdt_label);
            }
        }

        while (currentOffset < SdtScheme.Opcodes_Offset)    //Skip the SDT key
            currentOffset++;

        while (currentOffset < inputFile.Length)
        {
            foreach (SDT_Label label in SdtScheme.SDT_Labels)
            {
                //The first thing to do is to check is if that the current offset, a label should be placed or not
                if ((label.Offset + SdtScheme.Opcodes_Offset) == currentOffset)   //The offset in the list of labels is relative to the where the opcodes start
                {
                    SDT_Opcode label_opcode = new()
                    {
                        Name = "Label",
                        Parameters = { label.Name }
                    };
                    SdtScheme.Opcodes.Add(label_opcode);
                }
            }
            SDT_Opcode opcode = ParseOpcode(inputFile, ref currentOffset, encoding, SdtScheme.SDT_Labels);

            if (opcode.Name != "")
                SdtScheme.Opcodes.Add(opcode);  //Only add to the SDTScheme if there was an actual opcode captured (unassigned opcodes are skipped by the game)
        }
    }
    
    /// <summary>
    /// 
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where the opcode starts.</param>
    /// <param name="encoding">Indicates in what encoding should all byte arrays that contain a string be parsed with.</param>
    /// <param name="sdtLabels">List of all the labels included currently in the SDT object.</param>
    /// <remarks>All of the parameters that aren't really necessary to decompiling the SDT file are parsed but not returned.</remarks>
    /// <returns>A SDT_Opcode object.</returns>
    private static SDT_Opcode ParseOpcode(byte[] inputFile, ref int currentOffset, Encoding encoding, List<SDT_Label> sdtLabels)
    {
        SDT_Opcode opcode = new();

        uint currentOpcode = BinaryPrimitives.ReadUInt16LittleEndian(inputFile.AsSpan(currentOffset, 2));
        currentOffset += 2;

        switch (currentOpcode)
        {
            case 0x1:
                {
                    //Checks if the game is in debug mode, otherwise it skips the entire if
                    opcode.Name = "DebugIF";       //In the logs it shows up as "DebugIF{"

                    uint bytesToSkip = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4)); //Indicates how many bytes to skip from the SDT file if the game detects that is not in debug mode
                    currentOffset += 4;

                    break;
                }
            case 0x2:
                {
                    //Open a MessageBoxA with the given parameter as the lpCaption.
                    opcode.Name = "DebugMessage";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //The message that will be shown in the MessageBox
                    break;
                }
            //Not understood
            case 0x4:
                {
                    opcode.Name = "GetSysModeNo";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    break;
                }
            
            //File IO
            case 0x500:
                {
                    //Opens a given web page through the default web browser
                    opcode.Name = "OpenUrlFiles";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //URL of the page
                    break;
                }
            case 0x501:
                {
                    //Opens a given .txt through the program associated with it in the user's system
                    opcode.Name = "OpenTextFiles";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Name of the text file
                    break;
                }
            case 0x502:
                {
                    //Opens a given folder. This is mostly used for the extras menus, where the developers always include extra content like sketches from the sprites, and so on. The engine takes into account
                    //both types of game editions, those with the download edition, where the extras are provided within the game's root folder, which is why the game tries to look into the game's base path first.
                    //For the users who buy the physical edition, the game comes with an installer, but that installer does not copy the extras folder onto the game's installation folder. For this case, the user
                    //is expected to put the disc drive onto when opening any extras. In order for the game to know which disc drive is the one that contains the game, it tries to find in the root path of
                    //each drive a file called disc.ini, and it reads the value from a key called "discKey". If this key matches with the one provided in this opcode, it means that the correct drive letter has been found.
                    opcode.Name = "OpenFolder";    //Called "OpenFoloder" in the debug logs

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag to store the result
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Value in the key "discKey" to expect in the disc.ini file
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Base folder name/path to open
                    break;
                }
            case 0x503:
                {
                    //Opens a given executable. This is mostly used for the extras menus, where in very rare cases they do include extra scenes but in another executable. The engine takes into account
                    //both types of game editions, those with the download edition, where the extras are provided within the game's root folder, which is why the game tries to look into the game's base path first.
                    //For the users who buy the physical edition, the game comes with an installer, but that installer does not copy the extras folder onto the game's installation folder. For this case, the user
                    //is expected to put the disc drive onto when opening any extras. In order for the game to know which disc drive is the one that contains the game, it tries to find in the root path of
                    //each drive a file called disc.ini, and it reads the value from a key called "discKey". If this key matches with the one provided in this opcode, it means that the correct drive letter has been found.
                    opcode.Name = "OpenEXE";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag to store the result
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Value in the key "discKey" to expect in the disc.ini file
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Base path with the name of the executable to open
                    break;
                }
            
            //Save files
            case 0x600:
                {
                    //Save the status of all of the global variables onto a save file (located inside the data folder). If the file does not exist,
                    //it'll be created. Global variables tend to be things like the list of unlocked scenes.
                    opcode.Name = "GlobalSave";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //The name of the save file
                    break;
                }
            case 0x601:
                {
                    opcode.Name = "GlobalLoad";


                    break;
                }
            case 0x602:
                {
                    opcode.Name = "LocalSaveCreate";
                    break;
                }
            //Not known what the opcode does
            case 0x603:
                {
                    opcode.Name = "LocalSave";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Name of the local save file to save
                    break;
                }
            //Not known what the opcode does
            case 0x604:
                {
                    opcode.Name = "LocalLoad";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Name of the local save file to load
                    break;
                }
            case 0x605:
                {
                    //All local save files have what the engine calls a "comment", which is simply a description of the current chapter in the game's story.
                    //This instruction serves to set this value onto a given save file.
                    opcode.Name = "SetSaveComment";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Name of the local save file to load
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //The new comment for the save file
                    break;
                }
            case 0x606:
                {
                    //All local save files have what the engine calls a "comment", which is simply a description of the current chapter in the game's story.
                    //This instruction serves to get the selected one during the Load and Save screens.
                    opcode.Name = "GetSaveComment";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Name of the local save file to load
                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));                //Flag slot to store the save's comment
                    break;
                }
            case 0x607:
                {
                    //A local save includes the date when it was created, follwing the SYSTEMTIME structure (https://learn.microsoft.com/en-us/windows/win32/api/minwinbase/ns-minwinbase-systemtime).
                    //This instruction is in charge of parsing a given local save and store the most relevant parameters of the obtained SYSTEMTIME for later us. It is used only to tell the user
                    //when the save was created, not much else.
                    opcode.Name = "GetSaveTime";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Name of the local save file to load
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag slot to store wYear
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag slot to store wMonth
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag slot to store wDay
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag slot to store wHour
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag slot to store wMinute
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Flag slot to store wSecond
                    break;
                }
            //Cannot confirm its parameters
            case 0x608:
                {
                    opcode.Name = "GetSaveCG";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0x609:
                {
                    opcode.Name = "GetSaveHeadAll";
                    break;
                }
            case 0x60A:
                {
                    //Looks for a given save file (located in the data folder), and stores the result of said search in a flag.
                    //This is used to know if the quick save feature should be activated or not.
                    opcode.Name = "SaveFileChk";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //The name of the save file
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //The flag number where to store the result of GetFileAttributesA towards the searched save file
                    break;
                }
            case 0x60B:
                {
                    opcode.Name = "GetSaveBuffCG";
                    break;
                }
            case 0x60C:
                {
                    opcode.Name = "LocalSaveEx";
                    break;
                }
            //Cannot confirm all of the variables
            case 0x60D:
                {
                    opcode.Name = "GetSaveTextNameOBJ";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //The name of the save file to load the message from
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //The ID of the OBJ where the quick save text will be stored
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //3
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //4
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //5
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //6
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //7
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //8
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //9: font height
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //10
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //11
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //12
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //13
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //14
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //15
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //16
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //17
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //The name of the font used for the message
                    break;
                }
            //Cannot confirm the meaning of all of the parameters
            case 0x60E:
                {
                    opcode.Name = "GetSaveTextOBJ";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //1
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //2
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //3
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //4
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //5
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //6
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //7
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //8
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //9
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //10
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //11
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //12
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //13
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //14
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //15
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //16
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //17
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //18
                    break;
                }
            
            //Backlog
            case 0x700:
                {
                    opcode.Name = "StartBakLog";
                    break;
                }
            case 0x701:
                {
                    opcode.Name = "EndBakLog";
                    break;
                }
            case 0x702:
                {
                    opcode.Name = "BakLogName";
                    break;
                }
            case 0x703:
                {
                    opcode.Name = "BakLogText";
                    break;
                }
            case 0x704:
                {
                    opcode.Name = "BakLogKoe";
                    break;
                }
            case 0x705:
                {
                    opcode.Name = "BakLogTxtPosX";
                    break;
                }
            case 0x706:
                {
                    opcode.Name = "BakLogTxtPosY";
                    break;
                }
            case 0x707:
                {
                    opcode.Name = "BakLogTxtLimitLR";
                    break;
                }
            case 0x708:
                {
                    opcode.Name = "BakLogNextLine";
                    break;
                }
            case 0x709:
                {
                    opcode.Name = "BakLogGetTxtPos";
                    break;
                }
            case 0x70A:
                {
                    opcode.Name = "BakLogKazu";
                    break;
                }
            case 0x70B:
                {
                    opcode.Name = "BakLogChk";
                    break;
                }
            case 0x70C:
                {
                    opcode.Name = "BakLogNameChk";
                    break;
                }
            case 0x70D:
                {
                    opcode.Name = "BakLogKoeChk";
                    break;
                }
            case 0x70E:
                {
                    opcode.Name = "BakLogReset";
                    break;
                }
            case 0x70F:
                {
                    opcode.Name = "SetKaigyouToFont";
                    break;
                }
            case 0x710:
                {
                    opcode.Name = "SetKaigyouToPixel";
                    break;
                }
            case 0x711:
                {
                    opcode.Name = "D_BakLogShadow";
                    break;
                }
            //Not understood
            case 0x712:
                {
                    opcode.Name = "BakLogONOFF";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            
            //Audio
            case 0x800:
                {
                    //Plays out an audio file on a given audio channel.
                    opcode.Name = "AudioPlay";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Get the channel number (Ayame.dll can have multiple sources of audio at the same time)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Indicates the folder where to load the file (which also indicates the file type)
                                                                                              //1: data04- (sound effect)
                                                                                              //2: data03- (voice)
                                                                                              //Anything else: data05- (background music)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Indicates if to check or not if the same channel is already the same file where asking it to play now.
                                                                                              //0: restart the channel regardless of the situation
                                                                                              //Anything else: if the file being loaded is the same as the one being asked to load,
                                                                                              //the channel won't restart the playback, it will keep ignore the petition of this opcode to
                                                                                              //avoid any unnecessary interruptions.                                                         
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding)); //Indicates the name of the file to play
                    break;
                }
            case 0x802:
                {
                    opcode.Name = "AudioStop";
                    break;
                }
            case 0x803:
                {
                    opcode.Name = "AudioPlayChk";
                    break;
                }
            case 0x804:
                {
                    opcode.Name = "AudioVolume";
                    break;
                }
            case 0x805:
                {
                    //When setting an audio channel, this can be used to determine if once it plays out it should loop forever by itself or not.
                    opcode.Name = "AudioRepeat";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Get the channel number (Ayame.dll can have multiple sources of audio at the same time)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Indicates the looping value of the channel.
                                                                                              //-1: loops forever
                                                                                              //Anything else: plays once
                    break;
                }
            case 0x806:
                {
                    opcode.Name = "AudioFadeTime";
                    break;
                }
            //Unable to verify what it does
            case 0x807:
                {
                    opcode.Name = "AudioFadeInTime";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0x808:
                {
                    opcode.Name = "AudioFadeOutTime";
                    break;
                }
            case 0x809:
                {
                    opcode.Name = "AudioFadeMode";
                    break;
                }
            case 0x80A:
                {
                    opcode.Name = "AudioCrossFadeINVolume";
                    break;
                }
            case 0x80B:
                {
                    opcode.Name = "AudioSetParmBGM";
                    break;
                }
            case 0x80C:
                {
                    opcode.Name = "AudioSetParmSE";
                    break;
                }
            case 0x80D:
                {
                    opcode.Name = "AudioSetParmKOE";
                    break;
                }
            case 0x80E:
                {
                    //Starts the playback of a given sound file. The file must be in the data00- folder.
                    opcode.Name = "BgmPlay";

                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Get the name of the sound file to play
                    break;
                }
            //Unable to verify what it does exactly
            case 0x810:
                {
                    opcode.Name = "BgmStop";
                    break;
                }
            case 0x811:
                {
                    opcode.Name = "KoePlay";
                    break;
                }
            case 0x812:
                {
                    opcode.Name = "KoeStop";
                    break;
                }
            case 0x813:
                {
                    opcode.Name = "KoeVolume";
                    break;
                }
            case 0x814:
                {
                    opcode.Name = "KoeStopR";
                    break;
                }
            case 0x815:
                {
                    opcode.Name = "AudioWait";
                    break;
                }
            //Not understood
            case 0x816:
                {
                    opcode.Name = "AudioWaitNotSkip";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0x817:
                {
                    opcode.Name = "AudioWaitInput";
                    break;
                }
            case 0x818:
                {
                    opcode.Name = "AudioWaitInputNotSkip";
                    break;
                }
            case 0x819:
                {
                    opcode.Name = "AudioVolumeMain";
                    break;
                }
            case 0x81A:
                {
                    opcode.Name = "KoeRepeat";
                    break;
                }
            //Not understood
            case 0x81B:
                {
                    opcode.Name = "CheckAudioPlay";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    break;
                }
            case 0x81C:
                {
                    opcode.Name = "VoiceLinkSet";
                    break;
                }
            case 0x81D:
                {
                    opcode.Name = "VoiceLinkRelease";
                    break;
                }
            case 0x81E:
                {
                    opcode.Name = "VoiceLinkSetVolume";
                    break;
                }
            case 0x81F:
                {
                    opcode.Name = "KoePlayTest";
                    break;
                }
            case 0x820:
                {
                    opcode.Name = "KoeStopTest";
                    break;
                }
            
            //Video
            case 0x900:
                {
                    opcode.Name = "PlayVideo";
                    break;
                }
            case 0x901:
                {
                    opcode.Name = "PlayVideoPos";
                    break;
                }
            case 0x902:
                {
                    opcode.Name = "ReleaseVideo";
                    break;
                }
            case 0x903:
                {
                    opcode.Name = "VideoWait";
                    break;
                }
            case 0x904:
                {
                    opcode.Name = "VideoWaitNotSkip";
                    break;
                }
            case 0x905:
                {
                    opcode.Name = "SetVideoVolume";
                    break;
                }
            case 0x906:
                {
                    opcode.Name = "GetVideoPlayMode";
                    break;
                }
            
            case 0xA00:
                {
                    //Sets up the main HWND for the game, and sets the new window in case of the user wants to go from fullscreen to windowed.
                    
                    //While it is necessary to be called to configure the HWND itself, its only parameter is only used when the game is using
                    //their legacy window style (no DirectX support nor resizable screen) and has the exclusive fullscreen mode activated. The
                    //former is hardcoded onto the main game's executable, and the latter is a value taken directly from the system.dat file.
                    //So, based on how the developers set up both variables, the parameter for this opcode is largely ignored.
                    opcode.Name = "SetDisplay";

                    string screenMode = GetNumericParameter(inputFile, ref currentOffset);  //0: windowed mode
                                                                                            //Else: fullscreen mode
                    break;
                }
            case 0xA01:
                {
                    opcode.Name = "GameEnd";
                    break;
                }
            case 0xA02:
                {
                    opcode.Name = "SetGameEndCall";
                    break;
                }
            case 0xA03:
                {
                    opcode.Name = "SystemReset";
                    break;
                }
            //Not verifiable
            case 0xA04:
                {
                    opcode.Name = "SystemResetEx";
                    break;
                }
            //Not yet properly understood
            case 0xA05:
                {
                    opcode.Name = "SetSkip";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xA07:
                {
                    opcode.Name = "SetSkipMode";
                    break;
                }
            case 0xA08:
                {
                    opcode.Name = "SkipStart";
                    break;
                }
            case 0xA09:
                {
                    opcode.Name = "SkipStartSEL";
                    break;
                }
            case 0xA0A:
                {
                    opcode.Name = "SkipStop";
                    break;
                }
            case 0xA0B:
                {
                    opcode.Name = "SkipReleaseLock";
                    break;
                }
            case 0xA0C:
                {
                    opcode.Name = "ObjStock";
                    break;
                }
            case 0xA0D:
                {
                    opcode.Name = "SetColorBG";
                    break;
                }
            //Not understood
            case 0xA0E:
                {
                    //No VK code higher than 0x91 will be considered valid to be used. Also, if the second parameter is equal or smaller than 3, the opcode won't do anything.
                    opcode.Name = "SetKeyInput";

                    string virtualKeyCode = GetNumericParameter(inputFile, ref currentOffset);  //This indicates the Virtual-Key code that will activate the call to the label
                    string virtualKeyCode_Value = byte.TryParse(virtualKeyCode, out byte vkByte)
                        ? GetVirtualKeyCode_Constant(vkByte)            // The value is a literal, parse it directly
                        : virtualKeyCode;                              // The value is an indirect reference (DI[...]/DG[...]/DT[...])

                    string unknownParameter = GetNumericParameter(inputFile, ref currentOffset);  //This parameter is not understood, but it must higher than 3.

                    opcode.Parameters.AddRange(virtualKeyCode_Value, unknownParameter);
                    break;
                }
            case 0xA0F:
                {
                    //Makes that a specific key press (set through a Virtual-Key code (https://learn.microsoft.com/en-us/windows/win32/inputdev/virtual-key-codes))
                    //call the instructions tied to a specific label. An example is how the ESC button makes the game load the label to close the game. No VK code
                    //higher than 0x91 will be considered valid to be used.
                    opcode.Name = "SetKeyInputCallLabel";

                    string virtualKeyCode = GetNumericParameter(inputFile, ref currentOffset);  //This indicates the Virtual-Key code that will activate the call to the label
                    string virtualKeyCode_Value = byte.TryParse(virtualKeyCode, out byte vkByte)
                        ? GetVirtualKeyCode_Constant(vkByte)            // The value is a literal, parse it directly
                        : virtualKeyCode;                              // The value is an indirect reference (DI[...]/DG[...]/DT[...])
                    

                    string destination_SeenNumber = GetNumericParameter(inputFile, ref currentOffset);  //This indicates the Seen number that contains the label to jump to

                    string destination_LabelName = GetStringParameter(inputFile, ref currentOffset, encoding);    //This indicates the name of the label to jump to

                    opcode.Parameters.AddRange(virtualKeyCode_Value, destination_SeenNumber, destination_LabelName);
                    break;
                }
            case 0xA10:
                {
                    opcode.Name = "SetKeyInputCall";
                    break;
                }
            case 0xA11:
                {
                    //Makes that a specific key press (set through a Virtual-Key code (https://learn.microsoft.com/en-us/windows/win32/inputdev/virtual-key-codes))
                    //jump to a specific label. No VK code higher than 0x91 will be considered valid to be used.
                    opcode.Name = "SetKeyInputJumpLabel";

                    string virtualKeyCode = GetNumericParameter(inputFile, ref currentOffset);                      //This indicates the Virtual-Key code that will activate the call to the label
                    string virtualKeyCode_Value = byte.TryParse(virtualKeyCode, out byte vkByte)
                        ? GetVirtualKeyCode_Constant(vkByte)                                                        // The value is a literal, parse it directly
                        : virtualKeyCode;                                                                           // The value is an indirect reference (DI[...]/DG[...]/DT[...])
                    

                    string destination_SeenNumber = GetNumericParameter(inputFile, ref currentOffset);              //This indicates the Seen number that contains the label to jump to

                    string destination_LabelName = GetStringParameter(inputFile, ref currentOffset, encoding);      //This indicates the name of the label to jump to

                    opcode.Parameters.AddRange(virtualKeyCode_Value, destination_SeenNumber, destination_LabelName);
                    break;
                }
            case 0xA12:
                {
                    opcode.Name = "SetKeyInputJump";
                    break;
                }
            //Not understood
            case 0xA13:
                {
                    opcode.Name = "InsKeySelect";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            //Not understood
            case 0xA14:
                {
                    opcode.Name = "KeyInputPush";
                    break;
                }
            //Not understood
            case 0xA15:
                {
                    opcode.Name = "KeyInputPop";
                    break;
                }
            case 0xA16:
                {
                    opcode.Name = "ReleaseKeyInputStack";
                    break;
                }
            case 0xA17:
                {
                    //Sometimes the game might need to process an action while its doing something else, like playing the background music while
                    //some character sprites might be moving. In order to do that, it can at any point the engine can create a subprocess that will
                    //live associated with a partical Seen screen (in order to make it stop once that screen is gone to reduce memory usage). The label
                    //is probably used to make it easier to know what that subprocess is supposed to do.
                    opcode.Name = "SubProcLabel";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Process ID to use, which must be smaller than 0x100.
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Seen number that the subprocess will be associated to.
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding)); //Label name of the subprocess
                    break;
                }
            case 0xA18:
                {
                    opcode.Name = "SubProc";
                    break;
                }
            case 0xA19:
                {
                    //Clears the memory of the current process, used for when a subprocess is no longer needed. If used while no subprocess
                    //has been created, the game will complain that the current process is the main one.
                    opcode.Name = "ReleaseProc";
                    break;
                }
            case 0xA1A:
                {
                    opcode.Name = "ReleaseProcToNo";
                    break;
                }
            //Not understood
            case 0xA1B:
                {
                    opcode.Name = "GetProcOrgData";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    break;
                }
            case 0xA1C:
                {
                    opcode.Name = "LockProc";
                    break;
                }
            //Not understood
            case 0xA1D:
                {
                    //Not understood, it increases a global variable
                    opcode.Name = "ProcPriorityON";
                    break;
                }
            //Not understood
            case 0xA1E:
                {
                    opcode.Name = "ProcPriorityOFF";
                    break;
                }
            case 0xA1F:
                {
                    opcode.Name = "SetButtonOrgData";
                    break;
                }
            case 0xA20:
                {
                    opcode.Name = "SetButtonRect";
                    break;
                }
            //Not understood
            case 0xA21:
                {
                    opcode.Name = "SetButtonOBJ";
                    
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //ID of the Button array for this Button
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //2
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //3
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //4
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //5
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //6
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //7
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //8
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //9
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //10
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //11
                    break;
                }
            case 0xA22:
                {
                    //It seems to be used for creating a chain of buttons, so to indicate that if a button gets pressed, none of the other buttons in
                    //the same chain cannot be interacted with while the game is responding to the user's interaction with the former button.
                    opcode.Name = "SetButtonChain";

                    if (CheckIfMoreStringsAreRemaining(inputFile, ref currentOffset))   //In theory there should be at very least 1 parameter, but for safety mesures this is done
                    {
                        do
                        {
                            opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //ID of the Button array
                        } while(CheckIfMoreStringsAreRemaining(inputFile, ref currentOffset));  //Keep looping until there are no more parameters to get
                    }
                    break;
                }
            case 0xA23:
                {
                    opcode.Name = "ReleaseButtonChain";
                    break;
                }
            case 0xA24:
                {
                    opcode.Name = "SelectButton";
                    break;
                }
            case 0xA25:
                {
                    opcode.Name = "ReleaseButton";
                    break;
                }
            //Not understood
            case 0xA26:
                {
                    opcode.Name = "ReleaseButtonAll";
                    break;
                }
            //Not understood
            case 0xA27:
                {
                    opcode.Name = "StopButton";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            //Not understood
            case 0xA28:
                {
                    opcode.Name = "ButtonPush";
                    break;
                }
            //Not understood
            case 0xA29:
                {
                    opcode.Name = "ButtonPop";
                    break;
                }
            case 0xA2A:
                {
                    opcode.Name = "ReleaseButtonStack";
                    break;
                }
            case 0xA2B:
                {
                    opcode.Name = "SetTextBox";
                    break;
                }
            case 0xA2C:
                {
                    opcode.Name = "SetTextBoxEx";
                    break;
                }
            case 0xA2D:
                {
                    opcode.Name = "ReleaseTextBox";
                    break;
                }
            case 0xA2E:
                {
                    opcode.Name = "SetFontBox";
                    break;
                }
            case 0xA2F:
                {
                    opcode.Name = "ReleaseFontBox";
                    break;
                }
            case 0xA30:
                {
                    opcode.Name = "MouseOnOff";
                    break;
                }
            case 0xA31:
                {
                    opcode.Name = "MousePos";
                    break;
                }
            case 0xA32:
                {
                    opcode.Name = "SetMouseCursor";
                    break;
                }
            case 0xA33:
                {
                    opcode.Name = "StartAutoMode";
                    break;
                }
            case 0xA34:
                {
                    opcode.Name = "StopAutoMode";
                    break;
                }
            case 0xA35:
                {
                    opcode.Name = "GetKey";
                    break;
                }
            case 0xA36:
                {
                    opcode.Name = "GetMouseWheel";
                    break;
                }
            case 0xA37:
                {
                    opcode.Name = "GetMouseWheelEx";
                    break;
                }
            case 0xA38:
                {
                    opcode.Name = "ResetWheelCount";
                    break;
                }
            case 0xA39:
                {
                    opcode.Name = "GetMouseInputDT";
                    break;
                }
            case 0xA3A:
                {
                    opcode.Name = "GetMouseDT";
                    break;
                }
            case 0xA3B:
                {
                    opcode.Name = "GetMousePushDT";
                    break;
                }
            //Not understood
            case 0xA3C:
                {
                    opcode.Name = "ClearMousePushDT";
                    break;
                }
            case 0xA3D:
                {
                    //A simple if statement like in any normal language.
                    opcode.Name = "if";    //'if{' according to the debug logs
                    
                    opcode.Parameters.Add(EvaluateCondition(inputFile, ref currentOffset)); //Get the entire if condition
                    uint jumpOffset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));  //Get the relative offset from the beginning of the opcode region to where to jump if the condition is not met
                    currentOffset += 4;
                    break;
                }
            case 0xA3E:
                {
                    //A simple else statement like in any normal language.
                    opcode.Name = "else";  //'else{' according to the debug logs

                    uint jumpOffset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));  //Get the relative offset from the beginning of the opcode region to where to jump if the condition is not met
                    currentOffset += 4;
                    break;
                }
            case 0xA3F:
                {
                    opcode.Name = "while";  //'while{' according to the debug logs

                    opcode.Parameters.Add(EvaluateCondition(inputFile, ref currentOffset)); //Get the entire while condition
                    uint jumpOffset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));  //Get the relative offset from the beginning of the opcode region to where to jump if the condition is not met
                    currentOffset += 4;
                    break;
                }
            case 0xA40:
                {
                    //Just the standard C function, it stops the current loop that is being done
                    opcode.Name = "break";

                    uint loggingOffset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));   //Current offset, only used for debugging purposes
                    currentOffset += 4;
                    uint breakOffset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));   //When this opcode gets accessed, indicates at what offset relative to the opcodes to jump to
                    currentOffset += 4;
                    break;
                }
            case 0xA41:
                {
                    //Just the standard C function, skips the current iteration of the loop
                    opcode.Name = "continue";

                    uint continueOffset = BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));   //When this opcode gets accessed, indicates at what offset relative to the opcodes to jump to
                    currentOffset += 4;
                    break;
                }
            case 0xA42:
                {
                    //Simple goto statement, jumps to an arbitrary piece of code.
                    opcode.Name = "goto";   //'GOTO' in the debug logs

                    int labelListOffset = BinaryPrimitives.ReadInt32LittleEndian(inputFile.AsSpan(currentOffset, 4));  //Get the offset relative to the label list where it specifies the offset to jump to (which is relative to the opcode region)
                    opcode.Parameters.Add(GetNameLabelList(sdtLabels, labelListOffset, encoding));
                    currentOffset += 4;
                    break;
                }
            case 0xA43:
                {
                    opcode.Name = "Call";
                    break;
                }
            case 0xA44:
                {
                    //Jumps to a specific label from another Seen file, and then go back to the original Seen file once the new Seen has ended to do its thing
                    opcode.Name = "FarCallLabel";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the Seen nummber to jump to
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));   //Indicates the name of the label to jump to
                    break;
                }
            case 0xA45:
                {
                    opcode.Name = "FarCall";
                    break;
                }
            case 0xA46:
                {
                    opcode.Name = "ReleaseCallStack";
                    break;
                }
            //Not understood
            case 0xA47:
                {
                    opcode.Name = "return";
                    break;
                }
            case 0xA48:
                {
                    //Jumps to the beginning of a specific Seen file
                    opcode.Name = "Jump";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Indicates the Seen nummber to jump to
                    break;
                }
            case 0xA49:
                {
                    //Jumps to the beginning of a label of a specific Seen file
                    opcode.Name = "JumpLabel";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //Indicates the Seen nummber to jump to
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the name of the label to jump to
                    break;
                }
            case 0xA4A:
                {
                    //Makes the user wait for a determined amount of miliseconds, but it can be skipped if skip mode is enabled.
                    opcode.Name = "Wait";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //In ms, the amount of time the user will have to wait
                    break;
                }
            case 0xA4B:
                {
                    //Makes the user wait for a determined amount of miliseconds no matter what, even if skip mode is enabled.
                    opcode.Name = "WaitNotSkip";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //In ms, the amount of time the user will have to wait
                    break;
                }
            case 0xA4C:
                {
                    opcode.Name = "WaitInput";
                    break;
                }
            case 0xA4D:
                {
                    opcode.Name = "WaitInputNotSkip";
                    break;
                }
            case 0xA4E:
                {
                    opcode.Name = "StopInput";
                    break;
                }
            case 0xA4F:
                {
                    opcode.Name = "StopInputNotSkip";
                    break;
                }
            case 0xA50:
                {
                    opcode.Name = "WaitEffect";
                    break;
                }
            case 0xA51:
                {
                    //Just keeps looping the same opcode over and over again.
                    opcode.Name = "Loop";
                    break;
                }
            case 0xA52:
                {
                    opcode.Name = "CountStart";
                    break;
                }
            case 0xA53:
                {
                    opcode.Name = "CountStop";
                    break;
                }
            case 0xA54:
                {
                    opcode.Name = "Count";
                    break;
                }
            case 0xA55:
                {
                    opcode.Name = "CountNotSkip";
                    break;
                }
            case 0xA56:
                {
                    opcode.Name = "CountInput";
                    break;
                }
            case 0xA57:
                {
                    opcode.Name = "CountInputNotSkip";
                    break;
                }
            case 0xA58:
                {
                    opcode.Name = "GetCountTime";
                    break;
                }
            case 0xA59:
                {
                    opcode.Name = "CountStart";
                    break;
                }
            case 0xA5A:
                {
                    opcode.Name = "strcmp";
                    break;
                }
            case 0xA5B:
                {
                    opcode.Name = "SetDispFPS";
                    break;
                }
            case 0xA5C:
                {
                    opcode.Name = "CountPouse";
                    break;
                }
            case 0xA5D:
                {
                    opcode.Name = "CountPouseEx";
                    break;
                }
            case 0xA5E:
                {
                    opcode.Name = "CountXspeed";
                    break;
                }
            case 0xA5F:
                {
                    opcode.Name = "CountXspeedEx";
                    break;
                }
            case 0xA60:
                {
                    opcode.Name = "GetCountTimeEx";
                    break;
                }
            case 0xA61:
                {
                    opcode.Name = "SetCountTimeEx";
                    break;
                }
            case 0xA62:
                {
                    opcode.Name = "AllCountStart";
                    break;
                }
            case 0xA63:
                {
                    opcode.Name = "AllCountXspeed";
                    break;
                }
            case 0xA64:
                {
                    opcode.Name = "AllCountStop";
                    break;
                }
            case 0xA65:
                {
                    opcode.Name = "AllCountPouse";
                    break;
                }
            case 0xA66:
                {
                    opcode.Name = "GetAllCountTime";
                    break;
                }
            case 0xA67:
                {
                    opcode.Name = "SetAllCountTime";
                    break;
                }
            //Not understood
            case 0xA68:
                {
                    opcode.Name = "MouseHide";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xA69:
                {
                    opcode.Name = "SetButtonUpDown";
                    break;
                }
            case 0xA6A:
                {
                    opcode.Name = "MouseCheckBarrage";
                    break;
                }
            case 0xA6B:
                {
                    opcode.Name = "MouseCheckBarrageReset";
                    break;
                }
            case 0xA6C:
                {
                    opcode.Name = "MouseCheckDistance";
                    break;
                }
            case 0xA6D:
                {
                    opcode.Name = "MouseCapture";
                    break;
                }
            case 0xA6E:
                {
                    opcode.Name = "MouseCheckMovePoint";
                    break;
                }
            //Not understood
            case 0xA6F:
                {
                    opcode.Name = "MacroPriority_Set";
                    break;
                }
            //Not understood
            case 0xA70:
                {
                    opcode.Name = "MacroPriority";
                    break;
                }
            //Not understood
            case 0xA71:
                {
                    opcode.Name = "ReleaseKeyInputall";
                    break;
                }
            case 0xA72:
                {
                    opcode.Name = "MouseCheckClickCount";
                    break;
                }
            case 0xA73:
                {
                    opcode.Name = "MouseCheckClickCountReset";
                    break;
                }
            case 0xA74:
                {
                    opcode.Name = "AutoModeVoiceWait";
                    break;
                }
            case 0xA75:
                {
                    opcode.Name = "InProcCallLabel";
                    break;
                }
            case 0xA76:
                {
                    opcode.Name = "InProcCall";
                    break;
                }
            case 0xA77:
                {
                    opcode.Name = "InProcJumpLabel";
                    break;
                }
            case 0xA78:
                {
                    opcode.Name = "SetKeyInputJump";
                    break;
                }
            case 0xA79:
                {
                    opcode.Name = "ButtonInputOneLock";
                    break;
                }
            case 0xA7A:
                {
                    opcode.Name = "CheckSkip";
                    break;
                }
            case 0xA7B:
                {
                    opcode.Name = "GetScriptNo";
                    break;
                }
            case 0xA7C:
                {
                    opcode.Name = "D_WaitEffectInput";
                    break;
                }
            case 0xA7D:
                {
                    opcode.Name = "D_WaitEffectInputNotSkip";
                    break;
                }
            case 0xA7E:
                {
                    opcode.Name = "SetTextAllShow";
                    break;
                }
            case 0xA7F:
                {
                    opcode.Name = "LoadInsCallLock";
                    break;
                }
            case 0xA80:
                {
                    opcode.Name = "LoadToReturn";
                    break;
                }
            case 0xA81:
                {
                    opcode.Name = "GetGameEndMode";
                    break;
                }
            //Not understood
            case 0xA82:
                {
                    opcode.Name = "ClearKeyPushDT";
                    break;
                }
            case 0xA83:
                {
                    opcode.Name = "StopButtonNoReset";
                    break;
                }
            //Not understood
            case 0xA84:
                {
                    opcode.Name = "ReleaseButtonNoReset";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            //Not understood
            case 0xA85:
                {
                    opcode.Name = "ReleaseButtonAllNoReset";
                    break;
                }
            case 0xA86:
                {
                    opcode.Name = "ChengeSelectCG";
                    break;
                }
            case 0xA87:
                {
                    opcode.Name = "ReLoadChengeCG";
                    break;
                }
            case 0xA88:
                {
                    opcode.Name = "GetChengeSelectCGNo";
                    break;
                }
            
            //Flags
            case 0xB00:
                {
                    //Reset all of the values stored in the DI flags.
                    opcode.Name = "InitDI";
                    break;
                }
            case 0xB01:
                {
                    //Reset all of the values stored in the DG flags.
                    opcode.Name = "InitDG";
                    break;
                }
            case 0xB02:
                {
                    //Reset all of the values stored in the DT flags.
                    opcode.Name = "InitDT";
                    break;
                }
            case 0xB03:
                {
                    //Reset all of the strings stored in the SI flags.
                    opcode.Name = "InitSI";
                    break;
                }
            case 0xB04:
                {
                    //Reset all of the strings stored in the SG flags.
                    opcode.Name = "InitSG";
                    break;
                }
            case 0xB05:
                {
                    //Reset all of the strings stored in the ST flags.
                    opcode.Name = "InitST";
                    break;
                }
            //Not understood
            case 0xB06:
                {
                    opcode.Name = "HenSetRange";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xB07:
                {
                    //Sets the value of a given DI, DG or DT flag.
                    opcode.Name = "[] = Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the given value
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value to store in the given flag
                    break;
                }
            case 0xB08:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] + [Second operand]
                    opcode.Name = "Num + Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the given value
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB09:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] - [Second operand]
                    opcode.Name = "Num - Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB0A:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] * [Second operand]
                    opcode.Name = "Num * Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB0B:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] / [Second operand]
                    opcode.Name = "Num / Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB0C:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] % [Second operand]
                    opcode.Name = "Num % Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB0D:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] & [Second operand]
                    opcode.Name = "Num & Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB0E:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] | [Second operand]
                    opcode.Name = "Num | Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB0F:
                {
                    //Sets the value of a given DI, DB or DT flag by doing the following operation: [First operand] ^ [Second operand]
                    opcode.Name = "Numm ^ Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the first operand
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the value of the second operand
                    break;
                }
            case 0xB10:
                {
                    //Set the value of a given DT, DG or DI flag slot with an arithmetic expression.
                    opcode.Name = "[] = [+-*/%&|^] Num";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));                //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(EvaluateArithmeticExpression(inputFile, ref currentOffset));  //Indicates the arithmetic expression that will be calculated
                    break;
                }
            case 0xB11:
                {
                    //Generates a uniform random 32-bit integer in the inclusive range [min(a, b), max(a, b)] and stores it into the target DX flag.
                    opcode.Name = "RAND";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the mininum value that the result can be
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the maximum value that the result can be
                    break;
                }
            case 0xB12:
                {
                    //Calculates the horizontal offset x = ⌊r * cos(ϴ)⌋ for a point on a circle of a given radius (r) and angle (ϴ), storing the truncated integer result in the target DX flag.
                    opcode.Name = "CircleX";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the radius r in the equation
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the angle ϴ in the equation (in degrees)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the decimal precision n. When n > 0, the opcode
                                                                                                //angle ϴ by 10^n before converting it to radians.
                                                                                                //When n ≤ 0, the angle is used directly in whole degrees (ϴ * π/180).
                    break;
                }
            case 0xB13:
                {
                    //Calculates the vertical offset y = ⌊r * sin(ϴ)⌋ for a point on a circle of a given radius (r) and angle (ϴ), storing the truncated integer result in the target DX flag.
                    opcode.Name = "CircleY";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the radius r in the equation
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the angle ϴ in the equation (in degrees)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the decimal precision n. When n > 0, the opcode
                                                                                                //divides the angle ϴ by 10^n before converting it to radians.
                                                                                                //When n ≤ 0, the angle is used directly in whole degrees (ϴ * π/180).
                    break;
                }
            case 0xB14:
                {
                    //Computes the angle ϴ ∈ [0º, 360º) from a starting point (x_1, y_1) to a target point (x_2, y_2), scales it by 10^n for fixed-point precision,
                    // and stores the truncated integer result in the target DX flag.
                    opcode.Name = "Angle";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the start x position (x_1)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the start y position (y_1)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the target x position (x_2)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the target y position (y_2)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the decimal precision n. When n > 0, the opcode
                                                                                                //divides the angle by 10^n before converting it to radians.
                                                                                                //When n ≤ 0, the angle is used directly in whole degrees (ϴ * π/180).
                    break;
                }
            case 0xB15:
                {
                    //"Move Decimal Point Left" shifts the decimal point of a fixed-point integer n places to the left ⌊val/(10^n)⌋, truncating the fractional
                    //part and storing the integer result in the target DX flag.
                    opcode.Name = "mdpL";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the initial value to be modified
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates how many decimal places n to shift to the left. When n ≤ 0, the value
                                                                                                //is used directly. When n > 0, the opcode divides the initial value
                                                                                                //obtained as a parameter and truncates it to an integer.
                    break;
                }
            case 0xB16:
                {
                    //"Move Decimal Point Right" shifts the decimal point of a fixed-point integer n places to the right ⌊val * 10^n⌋, truncating the fractional
                    //part and storing the integer result in the target DX flag.
                    opcode.Name = "mdpR";

                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));        //Indicates the slot in the corresponding array of flags that will store the result
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Provides the initial value to be modified
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates how many decimal places n to shift to the right. When n ≤ 0, the value
                                                                                                //is used directly. When n > 0, the opcode multiplies the initial value
                                                                                                //obtained as a parameter and truncates it to an integer.
                    break;
                }
            case 0xB17:
                {
                    //Sets the value of a given SI, SG or ST flag. The idea is to use this like with "[] = Num", but this is aimed for strings.
                    opcode.Name = "SetStr";

                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));                //Indicates the slot of the corresponding array of flags that will store the given string
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the string to store in the given flag
                    break;
                }
            case 0xB18:
                {
                    //Sets the value of a given SI, SG or ST flag by concatenating two strings. The function used to do so is
                    //wsprintfA(flagSlot, "%s%s", firstString, secondString)
                    opcode.Name = "SetStrCat";

                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));                //Indicates the slot of the corresponding array of flags that will store the concatenated string
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the first string to be concatenated with the second one
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the second string to concatenate with the first one
                    break;
                }
            case 0xB19:
                {
                    //Sets the value of a given SI, SG or ST flag by converting a numeric value to a string. The function used to do so is
                    //sprintf(flagSlot, Format: "%d", setStrNum_Number);
                    opcode.Name = "SetStrNum";

                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));        //Indicates the slot of the corresponding array of flags that will store the numeric value
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the number that will be converted to a string
                    break;
                }
            case 0xB1A:
                {
                    //Sets the value of a given SI, SG or ST flag by converting a numeric value to a string. The difference with the opcode "SetStrNum" is that
                    //the Z stands for "Zenkaku", or full-width, implying that the numeric value gets converted to a full-width Shift-JIS string.
                    opcode.Name = "SetStrNumZ";

                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));        //Indicates the slot of the corresponding array of flags that will store the numeric value
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the number that will be converted to a full-width string
                    break;
                }
            case 0xB1B:
                {
                    //Some sort of interface to the standard C function vsprintf. It takes a string that can be parametized and stores
                    //it onto a specific flag.
                    opcode.Name = "StrPrintf";

                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));                //Get the flag slot where to store the resulting string
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Get the initial string

                    if (CheckIfMoreStringsAreRemaining(inputFile, ref currentOffset))                   //In theory there should be at very least 1 parameter, but for safety mesures this is done
                    {
                        do
                        {
                            opcode.Parameters.Add(GetVSprintFParameter(inputFile, ref currentOffset, encoding));
                        } while(CheckIfMoreStringsAreRemaining(inputFile, ref currentOffset));          //Keep looping until there are no more parameters to get
                    }
                    break;
                }
            case 0xB1C:
                {
                    //Some sort of interface to the standard C function vsprintf. It takes a string that can be parametized and stores
                    //it onto a specific flag. The main difference with "StrPrintf" is that once the final string has been built, it
                    //gets converted to a full-width Shift-JIS string.
                    opcode.Name = "StrPrintfZ";

                    opcode.Parameters.Add(GetFlagSlot_SX(inputFile, ref currentOffset));                //Get the flag slot where to store the resulting string
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Get the initial string

                    if (CheckIfMoreStringsAreRemaining(inputFile, ref currentOffset))                   //In theory there should be at very least 1 parameter, but for safety mesures this is done
                    {
                        do
                        {
                            opcode.Parameters.Add(GetVSprintFParameter(inputFile, ref currentOffset, encoding));
                        } while(CheckIfMoreStringsAreRemaining(inputFile, ref currentOffset));          //Keep looping until there are no more parameters to get
                    }
                    break;
                }
            
            //OBJ and CGB (CG buffer)
            case 0xD00:
                {
                    //Is the engine's scene-commit and display synchronization opcode: it snapshots the current frame buffer if a screen transition is armed,
                    //triggers a render pass, and blocks the script thread until the frame has been presented.
                    opcode.Name = "Disp";
                    break;
                }
            case 0xD01:
                {
                    //It does the same as the "Disp" opcode, but with a blocking wait loop that holds script execution until active screen transitions and
                    //per-call-stack-depth effect animations finish.
                    opcode.Name = "DispWait";
                    break;
                }
            case 0xD02:
                {
                    //Makes an OBJ visible or invisible. This is necessary to be run at least once to set the opacity of the specified image.
                    opcode.Name = "ShowOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Get the ID of the OBJ to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //0: selected OBJ is invisible
                                                                                              //Anything else: selected OBJ is visible
                    break;
                }
            case 0xD03:
                {
                    //Load an image file into a selected CG buffer slot.
                    opcode.Name = "LoadCGB";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //Indicates the CGB slot where to store the image file
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the name of the image file to load onto the selected CGB
                    break;
                }
            case 0xD04:
                {
                    //Copy an image that is loaded in a OBJ slot and copy it onto an CG buffer slot (it copies both its surface and the asset file name)
                    opcode.Name = "OBJCopyToCGB";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the destination CGB slot
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ slot where the images resides in
                    break;
                }
            case 0xD05:
                {
                    //Copy a CG that is stored on a CGB slot onto another CGB slot
                    opcode.Name = "CGBCopyToCGB";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the destination CGB slot
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the source CGB slot
                    break;
                }
            case 0xD06:
                {
                    //Releases all of the information associated with a given CGB slot.
                    opcode.Name = "ReleaseCGB";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the CGB slot to destroy
                    break;
                }
            case 0xD07:
                {   
                    //Releases all of the information associated with a given CGB slot, just like with "ReleaseCGB", but in this case it does
                    //it within a range of CGB slots. If the user inputs the the paramters in the incorrect order, the game acknowledges that
                    //fact and proceeds with the correct range of CGB slots.
                    opcode.Name = "ReleaseCGBRange";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the first CGB slot to destroy
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the last CGB slot to destroy
                    break;
                }
            case 0xD08:
                {
                    //Loads a given image from the data00- folder onto a OBJ slot.
                    opcode.Name = "LoadOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));               //Indicates the OBJ slot to store the image
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));      //Indicates the name of file to load
                    break;
                }
            case 0xD09:
                {
                    //Attaches an existing CG buffer slot to a OBJ slot without copying any of its pixel data. This is done by shallow-copying the
                    //GdiSoftwareSurface descriptor and the surface ID. When linking a OBJ to a CB buffer, it means that if said buffer gets updated
                    //in some way or another, the same will happen to the OBJ slot.
                    opcode.Name = "CGBLink";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ slot where the linked data will be copied at
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the CGB slot where the actual image data is in
                    break;
                }
            case 0xD0A:
                {
                    //Performs a deep copy of all the information contained in a CGB slot to an OBJ slot, while ensuring that any change that said CG buffer
                    //later down the line does not affect the OBJ slot (this is the main difference with "CGBLink").
                    opcode.Name = "CGBCopy";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ slot where the image data will be copied at
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the CGB slot where the image data is copied from
                    break;
                }
            case 0xD0B:
                {
                    //Unloads and resets an OBJ slot, invalidating its screen region if it was currently visible so the renderer erases it cleanly on the next frame.
                    opcode.Name = "ReleaseOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Get the OBJ number
                    break;
                }
            //1 parameter still not fully understood
            case 0xD0C:
                {
                    //Appends a new animation keyframe entry to the scene's of an OBJ animation table.
                    opcode.Name = "SetAniPat";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID slot that hosts the animation table
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the ID of the CGB slot that holds the image. It must be loaded with the
                                                                                                //corresponding image already.
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the duration of the specified frame in miliseconds
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Not fully understood
                    break;
                }
            //1 parameter still not fully understood
            case 0xD0D:
                {
                    //Simmilar to "SetAniPat", it adds a new animation keyframe to the scen's of an OBJ animation table, which holds 1000 entries, but in
                    //this opcode, the user can select the exact slot in the animation table where the keyframe will go.
                    opcode.Name = "SetAniPatEx";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID slot that hosts the animation table
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the slot ID in the animation table that will hold the animation data
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the ID of the CGB slot that holds the image. It must be loaded with the
                                                                                                //corresponding image already.
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the duration of the specified frame in miliseconds
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Not fully understood
                    break;
                }
            case 0xD0E:
                {
                    //Stops and resets the CGB animation playlist of an OBJ without unloading the CGB data in itself.
                    opcode.Name = "ReleaseAniPat";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that is going to be used
                    break;
                }
            case 0xD0F:
                {
                    //Rewrings a CGB animation playlist back to the first keyframe, stops playback and, and ensures that the first frame
                    //is ready to be rendered.
                    opcode.Name = "InitAni";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that is going to be used
                    break;
                }
            case 0xD10:
                {
                    //Starts, stops, or switches the loop mode of a CGB animation playlist
                    opcode.Name = "SetAniPlay";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that is going to be used
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Sets the playback mode of the animation.
                                                                                                //0: the animation is stopped.
                                                                                                //1: plays once and it stops.
                                                                                                //2: loops forever (any frame that is labelled as
                                                                                                //an introductory frame will be skipped in subsequent loop)
                    break;
                }
            case 0xD11:
                {
                    //Loads a given .AM2 image file onto an OBJ, and can indicate how is the playback of said file going to be.
                    opcode.Name = "AniMovePlay";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //Indicates the OBJ ID that is going to store list of image frames
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the name of the AM2 file to load
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //Indicates the type of playback that will happen for the given file.
                                                                                                        //0: stop playback.
                                                                                                        //1: play the animation once.
                                                                                                        //2: keep looping the animation forever (the type of looping is not decided in this opcode)
                    break;
                }
            case 0xD12:
                {
                    //Stops immediately the playback of the animation that is being held inside a given OBJ slot, without unloading the AM2 file.
                    opcode.Name = "AniMoveStop";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that hosts the selected animation
                    break;
                }
            case 0xD13:
                {
                    //Play an already loaded AM2 animation on a OBJ slot, while stopping all of the other events until the animation has completely finished.
                    //The animation itself can be skipped by triggering the skip text option.
                    opcode.Name = "AniMoveWait";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that hosts the selected animation
                    break;
                }
            case 0xD14:
                {
                    //Play an already loaded AM2 animation on a OBJ slot, while stopping all of the other events until the animation has completely finished.
                    opcode.Name = "AniMoveWaitNotSkip";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that hosts the selected animation
                    break;
                }
            case 0xD15:
                {
                    //Play an already loaded AM2 animation on a OBJ slot, while stopping all of the other events until the animation has completely finished.
                    //The animation itself can be skipped by triggering the skip text option, or by pressing the button to go to the next message.
                    opcode.Name = "AniMoveWaitInput";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that hosts the selected animation
                    break;
                }
            case 0xD16:
                {
                    //Play an already loaded AM2 animation on a OBJ slot, while stopping all of the other events until the animation has completely finished.
                    //The animation itself can be skipped by pressing the button to go to the next message.
                    opcode.Name = "AniMoveWaitInputNotSkip";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the OBJ ID that hosts the selected animation
                    break;
                }
            //To be understood
            case 0xD17:
                {
                    opcode.Name = "TextOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));
                    break;
                }
            //To be understood
            case 0xD18:
                {
                    opcode.Name = "TextCGB";
                    break;
                }
            //To be understood
            case 0xD19:
                {
                    opcode.Name = "TextOBJEx";
                    break;
                }
            //To be understood
            case 0xD1A:
                {
                    opcode.Name = "TextCGBEx";
                    break;
                }
            //Need a real case to confirm how it is used
            case 0xD1B:
                {
                    //While it is not clear what kind of images do host these images, the idea is that an image used in this function should be structured like this:
                    //"[0][1][2][3][4][5][6][7][8][9]" (without the brackets). It is important that all images should be all evenly spaced out, so that the game can
                    //obtain each number from the image correctly. The idea is that instead of having 1 image per number, the developer can store all of the numbers
                    //of a certain type of design within 1 image.
                    opcode.Name = "NumOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the target OBJ slot that will render the desired numerical value
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the source CGB slot that hosts the image with all of the possible numbers
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates how many extra slots in the CGB have (for extra characters that can be anything else)
                                                                                                //0: only goes from 0 to 9
                                                                                                //1: it contains 1 extra sprite
                                                                                                //2: it contains 2 extra sprites
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates if the leading zeros based from the desired value should be padded out or not
                                                                                                //0: suppress leading zeros
                                                                                                //Anything else: pad with leading zeros
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the amount of maximum amount of numbers the user wants to display
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the actual numerical value to render
                    break;
                }
            //Need a real case to confirm how it is used
            case 0xD1C:
                {
                    //While it is not clear what kind of images do host these images, the idea is that an image used in this function should be structured like this:
                    //"[0][1][2][3][4][5][6][7][8][9]" (without the brackets). It is important that all images should be all evenly spaced out, so that the game can
                    //obtain each number from the image correctly. The idea is that instead of having 1 image per number, the developer can store all of the numbers
                    //of a certain type of design within 1 image. All in all, this does the same as the opcode "NumOBJ", with the only difference being the target
                    //being a CGB slot rather than an OBJ one.
                    opcode.Name = "NumCGB";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the target CGB slot that will render the desired numerical value
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the source CGB slot that hosts the image with all of the possible numbers
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates how many extra slots in the CGB have (for extra characters that can be anything else)
                                                                                                //0: only goes from 0 to 9
                                                                                                //1: it contains 1 extra sprite
                                                                                                //2: it contains 2 extra sprites
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates if the leading zeros based from the desired value should be padded out or not
                                                                                                //0: suppress leading zeros
                                                                                                //Anything else: pad with leading zeros
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the amount of maximum amount of numbers the user wants to display
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Indicates the actual numerical value to render
                    break;
                }
            case 0xD1D:
                {
                    //Positions an OBJ on the screen. The idea is to use this function when placing an OBJ for the first time on the screen.
                    //The coordinate (0,0) is located at the upper-left corner of the game's window.
                    opcode.Name = "ObjPosDest";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Get the OBJ ID to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //X position of the image
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Y position of the image
                    break;
                }
            case 0xD1E:
                {
                    //Interface to the Windows API OffsetRect (https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-offsetrect),
                    //which displaces an existing RECT (placed with the coordinates through the ObjPosDest opcode) to a certain amount of offset.
                    opcode.Name = "ObjPosDestOffset";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Get the OBJ ID to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Amount of pixels to move in the x-axis
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Amount of pixels to move in the y-axis
                    break;
                }
            case 0xD1F:
                {
                    opcode.Name = "ObjPosScr";

                    
                    break;
                }
            case 0xD20:
                {
                    opcode.Name = "ObjPosScrOffset";
                    break;
                }
            case 0xD21:
                {
                    opcode.Name = "ObjSizDest";
                    break;
                }
            case 0xD22:
                {
                    opcode.Name = "ObjSizDestOffset";
                    break;
                }
            case 0xD23:
                {
                    opcode.Name = "ObjSizScr";
                    break;
                }
            case 0xD24:
                {
                    opcode.Name = "ObjSizScrOffset";
                    break;
                }
            case 0xD25:
                {
                    opcode.Name = "ObjSiz";
                    break;
                }
            case 0xD26:
                {
                    opcode.Name = "ObjSizOffset";
                    break;
                }
            case 0xD27:
                {
                    opcode.Name = "ObjRectDest";
                    break;
                }
            case 0xD28:
                {
                    opcode.Name = "ObjRectDestOffset";
                    break;
                }
            case 0xD29:
                {
                    opcode.Name = "ObjRectScr";
                    break;
                }
            case 0xD2A:
                {
                    opcode.Name = "ObjRectScrOffset";
                    break;
                }
            case 0xD2B:
                {
                    opcode.Name = "ObjRect";
                    break;
                }
            case 0xD2C:
                {
                    opcode.Name = "ObjRectOffset";
                    break;
                }
            case 0xD2D:
                {
                    opcode.Name = "ObjZoomMode";
                    break;
                }
            case 0xD2E:
                {
                    //Modifies the opacity level of an image.
                    opcode.Name = "ObjAlpha";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //Get the OBJ ID to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));   //From 0 to 255 (1 byte), indicates the level of opacity the OBJ will have
                    break;
                }
            case 0xD2F:
                {
                    opcode.Name = "ObjColor";
                    break;
                }
            case 0xD30:
                {
                    opcode.Name = "ObjValue";
                    break;
                }
            case 0xD31:
                {
                    opcode.Name = "ObjLight";
                    break;
                }
            case 0xD32:
                {
                    opcode.Name = "ObjSai";
                    break;
                }
            case 0xD33:
                {
                    opcode.Name = "CopyOBJ";
                    break;
                }
            case 0xD34:
                {
                    opcode.Name = "MoveOBJ";
                    break;
                }
            case 0xD35:
                {
                    opcode.Name = "ChengeOBJ";
                    break;
                }
            case 0xD36:
                {
                    opcode.Name = "BakToOBJ";
                    break;
                }
            case 0xD37:
                {
                    opcode.Name = "AllShowOBJ";
                    break;
                }
            case 0xD38:
                {
                    opcode.Name = "AllObjPosDestOffset";
                    break;
                }
            case 0xD39:
                {
                    opcode.Name = "AllObjPosScrOffset";
                    break;
                }
            case 0xD3A:
                {
                    opcode.Name = "AllObjSizDestOffset";
                    break;
                }
            case 0xD3B:
                {
                    opcode.Name = "AllObjSizScrOffset";
                    break;
                }
            case 0xD3C:
                {
                    opcode.Name = "AllObjSizOffset";
                    break;
                }
            case 0xD3D:
                {
                    opcode.Name = "AllObjRectDestOffset";
                    break;
                }
            case 0xD3E:
                {
                    opcode.Name = "AllObjRectScrOffset";
                    break;
                }
            case 0xD3F:
                {
                    opcode.Name = "AllObjRectOffset";
                    break;
                }
            case 0xD40:
                {
                    opcode.Name = "AllObjAlpha";
                    break;
                }
            case 0xD41:
                {
                    opcode.Name = "AllObjColor";
                    break;
                }
            case 0xD42:
                {
                    opcode.Name = "AllObjValue";
                    break;
                }
            case 0xD43:
                {
                    opcode.Name = "AllObjLight";
                    break;
                }
            case 0xD44:
                {
                    opcode.Name = "AllObjSai";
                    break;
                }
            case 0xD45:
                {
                    opcode.Name = "AllBakToOBJ";
                    break;
                }
            case 0xD46:
                {
                    opcode.Name = "ObjSpin";
                    break;
                }
            case 0xD47:
                {
                    opcode.Name = "AniMoveSpeedPuls";
                    break;
                }
            case 0xD48:
                {
                    opcode.Name = "AniMoveSpeedXX";
                    break;
                }
            case 0xD49:
                {
                    //As an alternative to AniMovePlay, this lets the user play animated .AM2 files. This presumably
                    //lets the user select the starting frame, but this opcode is clearly meant to only be used as a
                    //fallback to AniMovePlay, so this is probably just an older way to play animated images.
                    opcode.Name = "LoadOBJAniFrame";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //Indicates the OBJ ID that is going to store the animated frames
                    opcode.Parameters.Add(GetStringParameter(inputFile, ref currentOffset, encoding));  //Indicates the name of the .AM2 file to load
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));           //Indicates the starting frame that is going to play out
                    break;
                }
            case 0xD4A:
                {
                    opcode.Name = "LoadOBJTrans";
                    break;
                }
            case 0xD4B:
                {
                    opcode.Name = "CGBCopyTrans";
                    break;
                }
            case 0xD4C:
                {
                    opcode.Name = "OBJCopyToCGB";
                    break;
                }
            case 0xD4D:
                {
                    opcode.Name = "CGBCopyToCGB";
                    break;
                }
            case 0xD4E:
                {
                    opcode.Name = "OBJTransCopy";
                    break;
                }
            case 0xD4F:
                {
                    opcode.Name = "LoadOBJAniFrameTrans";
                    break;
                }
            case 0xD50:
                {
                    opcode.Name = "LoadOBJAniFrameTransEx";
                    break;
                }
            case 0xD51:
                {
                    opcode.Name = "GetObjPos";
                    break;
                }
            case 0xD52:
                {
                    opcode.Name = "AniMoveLoop";
                    break;
                }
            case 0xD53:
                {
                    opcode.Name = "ObjReColor";
                    break;
                }
            case 0xD54:
                {
                    opcode.Name = "AllReleaseOBJ";
                    break;
                }
            case 0xD55:
                {
                    opcode.Name = "AniMoveTrans";
                    break;
                }
            case 0xD56:
                {
                    opcode.Name = "AniMovePlayTrans";
                    break;
                }
            case 0xD57:
                {
                    opcode.Name = "DISPLock";
                    break;
                }
            //Not understood
            case 0xD58:
                {
                    opcode.Name = "ObjTrans";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xD59:
                {
                    opcode.Name = "GetObjFileName";
                    break;
                }
            //Not understood
            case 0xD5A:
                {
                    opcode.Name = "GetShowOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    break;
                }
            //Not understood
            case 0xD5B:
                {
                    opcode.Name = "GetObjSize";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetFlagSlot_DX(inputFile, ref currentOffset));
                    break;
                }
            case 0xD5C:
                {
                    opcode.Name = "ObjTransReSize";
                    break;
                }
            case 0xD5D:
                {
                    opcode.Name = "AniMovePlayCheck";
                    break;
                }
            case 0xD5E:
                {
                    opcode.Name = "GetObjFileNameEx";
                    break;
                }
            case 0xD5F:
                {
                    opcode.Name = "AniMoveSkipONOFF";
                    break;
                }
            case 0xD60:
                {
                    opcode.Name = "GetObjRect";
                    break;
                }
            //Not understood
            case 0xD61:
                {
                    opcode.Name = "AllHideReleaseOBJ";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xD62:
                {
                    opcode.Name = "D_AniMovePlayControl";
                    break;
                }
            case 0xD63:
                {
                    opcode.Name = "AniMoveListPlay";
                    break;
                }
            case 0xD64:
                {
                    opcode.Name = "AniMoveListPlayTrans";
                    break;
                }
            
            //Message window
            case 0xE00:
                {
                    opcode.Name = "MSGWNDNAME";
                    break;
                }
            case 0xE01:
                {
                    opcode.Name = "MSGWNDTEXT";
                    break;
                }
            case 0xE02:
                {
                    opcode.Name = "SEL";
                    break;
                }
            case 0xE03:
                {
                    opcode.Name = "SetInsStrNo";
                    break;
                }
            case 0xE04:
                {
                    opcode.Name = "R";
                    break;
                }
            case 0xE05:
                {
                    opcode.Name = "D";
                    break;
                }
            case 0xE06:
                {
                    opcode.Name = "PAUSE";
                    break;
                }
            case 0xE07:
                {
                    opcode.Name = "SetMsgWndMode";
                    break;
                }
            case 0xE08:
                {
                    opcode.Name = "MsgWndShow";
                    break;
                }
            case 0xE09:
                {
                    opcode.Name = "MsgWndObjShow";
                    break;
                }
            case 0xE0A:
                {
                    opcode.Name = "SelectMsgWnd";
                    break;
                }
            case 0xE0B:
                {
                    opcode.Name = "SelectSelWnd";
                    break;
                }
            case 0xE0C:
                {
                    opcode.Name = "SetFontNo";
                    break;
                }
            case 0xE0D:
                {
                    opcode.Name = "SetFontTypeFace";
                    break;
                }
            case 0xE0E:
                {
                    opcode.Name = "SetKaigyouToFont";
                    break;
                }
            case 0xE0F:
                {
                    opcode.Name = "SetKaigyouToPixel";
                    break;
                }
            case 0xE10:
                {
                    opcode.Name = "SetTextSpeed";
                    break;
                }
            case 0xE11:
                {
                    opcode.Name = "TxtDefaultColor";
                    break;
                }
            case 0xE12:
                {
                    opcode.Name = "TxtColorLock";
                    break;
                }
            case 0xE13:
                {
                    opcode.Name = "TxtColorON";
                    break;
                }
            case 0xE14:
                {
                    opcode.Name = "TxtColorOFF";
                    break;
                }
            case 0xE15:
                {
                    opcode.Name = "MsgWndBgColor";
                    break;
                }
            case 0xE16:
                {
                    opcode.Name = "MsgTxtClear";
                    break;
                }
            case 0xE17:
                {
                    opcode.Name = "SetTxtChengeFade";
                    break;
                }
            case 0xE18:
                {
                    opcode.Name = "SetTxtPutFade";
                    break;
                }
            case 0xE19:
                {
                    opcode.Name = "SetClickOBJ";
                    break;
                }
            case 0xE1A:
                {
                    opcode.Name = "TxtShadow";
                    break;
                }
            //Not understood
            case 0xE1B:
                {
                    opcode.Name = "SelEXflgparm";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xE1C:
                {
                    opcode.Name = "SelEXSet";
                    break;
                }
            case 0xE1D:
                {
                    opcode.Name = "SelEXLoop";
                    break;
                }
            case 0xE1E:
                {
                    opcode.Name = "SelEXEnd";
                    break;
                }
            case 0xE1F:
                {
                    opcode.Name = "D_SelEXShow";
                    break;
                }
            case 0xE20:
                {
                    opcode.Name = "GetSelCount";
                    break;
                }
            case 0xE21:
                {
                    opcode.Name = "GetSelObjNo";
                    break;
                }
            case 0xE22:
                {
                    opcode.Name = "GetSelObjPos";
                    break;
                }
            case 0xE23:
                {
                    opcode.Name = "GetSelKidoku";
                    break;
                }
            case 0xE24:
                {
                    opcode.Name = "MsgWndFrameReColor";
                    break;
                }
            case 0xE25:
                {
                    opcode.Name = "TxtKidokuSpeed";
                    break;
                }
            case 0xE26:
                {
                    opcode.Name = "SetKoeRepeatOBJ";
                    break;
                }
            case 0xE27:
                {
                    opcode.Name = "CheckMsgWait";
                    break;
                }
            case 0xE28:
                {
                    opcode.Name = "Click";
                    break;
                }
            case 0xE29:
                {
                    opcode.Name = "CheckMsgWndShow";
                    break;
                }
            case 0xE2A:
                {
                    opcode.Name = "SelEXPulsSet";
                    break;
                }
            case 0xE2B:
                {
                    opcode.Name = "SelEXPulsReSet";
                    break;
                }
            case 0xE2C:
                {
                    opcode.Name = "NoWaitR";
                    break;
                }
            
            //Effects
            //Partially understood
            case 0xF00:
                {
                    opcode.Name = "EFObjAlpha";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //ID of the OBJ to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Not understood, it seems to be related to the alpha
                    break;
                }
            //Not verified
            case 0xF01:
                {
                    opcode.Name = "EFAllAlpha";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xF02:
                {
                    opcode.Name = "EFAllBAlpha";
                    break;
                }
            case 0xF03:
                {
                    opcode.Name = "EFAllAlphaC";
                    break;
                }
            case 0xF04:
                {
                    opcode.Name = "EFAllBAlphaC";
                    break;
                }
            case 0xF05:
                {
                    opcode.Name = "EFAllColor";
                    break;
                }
            case 0xF06:
                {
                    opcode.Name = "EFAllBColor";
                    break;
                }
            case 0xF07:
                {
                    //Does the same as ObjAlpha, but with the difference that the change of opacity level is done through a
                    //transition.
                    opcode.Name = "EFSObjAlpha";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //ID of the OBJ to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //In ms, the amount of time that it takes to complete the transition
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //From 0 to 255 (1 byte), indicates the final level of opacity the OBJ will have
                    break;
                }
            //To be understood
            case 0xF08:
                {
                    opcode.Name = "EFSObjColor";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //ID of the OBJ to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //In ms, the amount of time that it takes to complete the transition
                    
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //short
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //short
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //short
                    break;
                }
            case 0xF09:
                {
                    opcode.Name = "EFSObjRectDest";
                    break;
                }
            case 0xF0A:
                {
                    opcode.Name = "EFSObjRectScr";
                    break;
                }
            case 0xF0B:
                {
                    opcode.Name = "EFSObjRectDestOffset";
                    break;
                }
            case 0xF0C:
                {
                    opcode.Name = "EFSObjRectScrOffset";
                    break;
                }
            case 0xF0D:
                {
                    opcode.Name = "EFSObjPosDest";
                    break;
                }
            case 0xF0E:
                {
                    opcode.Name = "EFSObjPosScr";
                    break;
                }
            case 0xF0F:
                {
                    //Does the same as ObjPosDestOffset, but with an ease-in/ease-out transition.
                    opcode.Name = "EFSObjPosDestOffset";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //ID of the OBJ to work with
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //In ms, the amount of time that it takes to complete the transition.
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Offset to displace the OBJ position (X axis)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Offset to displace the OBJ position (Y axis)
                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset)); //Easing mode, indicates the speed of the transition (read as a byte)
                                                                                              //1: ease-out
                                                                                              //2: ease-in
                                                                                              //Anything else: lineal
                    break;
                }
            case 0xF10:
                {
                    opcode.Name = "EFSObjPosScrOffset";
                    break;
                }
            case 0xF11:
                {
                    opcode.Name = "EFSObjSpin";
                    break;
                }
            case 0xF12:
                {
                    opcode.Name = "EFSObjPosSpinDest";
                    break;
                }
            case 0xF13:
                {
                    opcode.Name = "EFSObjPosSpinScr";
                    break;
                }
            case 0xF14:
                {
                    opcode.Name = "ObjShake";
                    break;
                }
            case 0xF15:
                {
                    opcode.Name = "ObjShakeEx";
                    break;
                }
            case 0xF16:
                {
                    opcode.Name = "EFASObjColor";
                    break;
                }
            case 0xF17:
                {
                    opcode.Name = "EFASObjRectDestOffset";
                    break;
                }
            case 0xF18:
                {
                    opcode.Name = "EFASObjRectScrOffset";
                    break;
                }
            case 0xF19:
                {
                    opcode.Name = "EFASObjPosDestOffset";
                    break;
                }
            case 0xF1A:
                {
                    opcode.Name = "EFASObjPosScrOffset";
                    break;
                }
            case 0xF1B:
                {
                    opcode.Name = "StopEffectLS";
                    break;
                }
            //Not understood
            case 0xF1C:
                {
                    opcode.Name = "EffectEnd";
                    break;
                }
            case 0xF1D:
                {
                    opcode.Name = "LoadMSK";
                    break;
                }
            case 0xF1E:
                {
                    opcode.Name = "ReleaseMSK";
                    break;
                }
            case 0xF1F:
                {
                    opcode.Name = "EFObjAlphaMsk";
                    break;
                }
            case 0xF20:
                {
                    opcode.Name = "EFAllAlphaMsk";
                    break;
                }
            case 0xF21:
                {
                    opcode.Name = "EFAllAlphaMskB";
                    break;
                }
            case 0xF22:
                {
                    opcode.Name = "EFAllAlphaMskC";
                    break;
                }
            case 0xF23:
                {
                    opcode.Name = "EFAllAlphaMskCB";
                    break;
                }
            case 0xF24:
                {
                    opcode.Name = "EFObjAlphaMskMove";
                    break;
                }
            case 0xF25:
                {
                    opcode.Name = "EFObjMskMove";
                    break;
                }
            case 0xF26:
                {
                    opcode.Name = "EFAllAlphaMskMove";
                    break;
                }
            case 0xF27:
                {
                    opcode.Name = "EFAllAlphaMskMoveB";
                    break;
                }
            case 0xF28:
                {
                    opcode.Name = "EFAllMskMove";
                    break;
                }
            case 0xF29:
                {
                    opcode.Name = "EFAllMskMoveB";
                    break;
                }
            case 0xF2A:
                {
                    opcode.Name = "EFAllAlphaMskCMove";
                    break;
                }
            case 0xF2B:
                {
                    opcode.Name = "EFAllAlphaMskCMoveB";
                    break;
                }
            case 0xF2C:
                {
                    opcode.Name = "EFAllMskCMove";
                    break;
                }
            case 0xF2D:
                {
                    opcode.Name = "EFAllMskCMoveB";
                    break;
                }
            case 0xF2E:
                {
                    opcode.Name = "EFAllAlphaZoom";
                    break;
                }
            case 0xF2F:
                {
                    opcode.Name = "EFAllAlphaZoomB";
                    break;
                }
            case 0xF30:
                {
                    opcode.Name = "EFAllAlphaZoomBak";
                    break;
                }
            case 0xF31:
                {
                    opcode.Name = "EFAllAlphaZoomBakB";
                    break;
                }
            //Not understood
            case 0xF32:
                {
                    opcode.Name = "EFAObjAlpha";

                    opcode.Parameters.Add(GetNumericParameter(inputFile, ref currentOffset));
                    break;
                }
            case 0xF33:
                {
                    opcode.Name = "EFAObjAlphaMsk";
                    break;
                }
            case 0xF34:
                {
                    opcode.Name = "EFAObjAlphaMskMove";
                    break;
                }
            case 0xF35:
                {
                    opcode.Name = "EFAObjMskMove";
                    break;
                }
            case 0xF36:
                {
                    opcode.Name = "EFGObjAlpha";
                    break;
                }
            case 0xF37:
                {
                    opcode.Name = "EFGObjAlphaMsk";
                    break;
                }
            case 0xF38:
                {
                    opcode.Name = "EFGObjAlphaMskMove";
                    break;
                }
            case 0xF39:
                {
                    opcode.Name = "EFGObjMskMove";
                    break;
                }
            case 0xF3A:
                {
                    opcode.Name = "Shake";
                    break;
                }
            case 0xF3B:
                {
                    opcode.Name = "ShakeBC";
                    break;
                }
            case 0xF3C:
                {
                    opcode.Name = "ShakeEx";
                    break;
                }
            case 0xF3D:
                {
                    opcode.Name = "ShakeBCEx";
                    break;
                }
            case 0xF3E:
                {
                    opcode.Name = "ProgEFON";
                    break;
                }
            case 0xF3F:
                {
                    opcode.Name = "ProgEFGroupON";
                    break;
                }
            case 0xF40:
                {
                    opcode.Name = "ProgEFOFF";
                    break;
                }
            case 0xF41:
                {
                    opcode.Name = "ProgEFSetMsk";
                    break;
                }
            case 0xF42:
                {
                    opcode.Name = "ProgEFSetMskPos";
                    break;
                }
            case 0xF43:
                {
                    opcode.Name = "ProgEFSetAlpha";
                    break;
                }
            case 0xF44:
                {
                    opcode.Name = "ProgEFSetMskMove";
                    break;
                }
            case 0xF45:
                {
                    opcode.Name = "ProgEFSetAlphaFade";
                    break;
                }
            case 0xF46:
                {
                    opcode.Name = "ProgEFCount";
                    break;
                }
            case 0xF47:
                {
                    opcode.Name = "ProgEFWait";
                    break;
                }
            case 0xF48:
                {
                    opcode.Name = "AllEFMode";
                    break;
                }
            case 0xF49:
                {
                    opcode.Name = "IsEffect";
                    break;
                }
            case 0xF4A:
                {
                    opcode.Name = "IsEffectALL";
                    break;
                }
            case 0xF4B:
                {
                    opcode.Name = "EFSObjXspeed";
                    break;
                }
            case 0xF4C:
                {
                    opcode.Name = "EFSObjPause";
                    break;
                }
            case 0xF4D:
                {
                    opcode.Name = "EffectLS_AniMoveTrans";
                    break;
                }
            case 0xF4E:
                {
                    opcode.Name = "EffectLS_Trans";
                    break;
                }
            case 0xF4F:
                {
                    opcode.Name = "EffectLS_TransReSize";
                    break;
                }
            
            case 0xFFFE:
                {   
                    //"if", "else" and "while" terminator statement. If it's for a "while" statement, it loops back to the beginning of the loop.
                    opcode.Name = "}";
                    
                    ushort blockType = BinaryPrimitives.ReadUInt16LittleEndian(inputFile.AsSpan(currentOffset, 2)); //Indicates if the block is an "if", "else" or "while"
                    currentOffset += 2;

                    // if (blockType == 0xA3F) //"while" block
                    // {
                    //     opcode.Parameters.Add("while");
                    //     opcode.Parameters.Add(
                    //         BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4)).ToString());    //Get the relative offset from the beginning of the opcode region to where this "while" loop starts
                    // }
                    // else if (blockType == 0xA3D)    //"if" block
                    // {
                    //     opcode.Parameters.Add("if");
                    //     opcode.Parameters.Add(
                    //         BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4)).ToString());    //Get the current offset (it's only used for debugging purposes in-game)
                    // }
                    // else    //"else" block
                    // {
                    //     opcode.Parameters.Add("else");
                    //     opcode.Parameters.Add(
                    //         BinaryPrimitives.ReadUInt32LittleEndian(inputFile.AsSpan(currentOffset, 4)).ToString());    //Get the current offset (it's only used for debugging purposes in-game)
                    // }

                    currentOffset += 4;

                    break;
                }
            default:
                {
                    //The game features some opcodes like 0x3, that really don't do anything at all. In that case
                    //the engine doesn't do anything.
                    currentOffset += 2;
                    break;
                }
                
        }
        return opcode;
    }

    /// <summary>
    /// Export the current SDTScheme to human-readable text.
    /// </summary>
    /// <returns>A string array of the resulting text file.</returns>
    public string[] Export()
    {
        List<string> sdtLines = [];
        int tabSpacing = 1;  //To make the code more appealing, a tab should be included to make the user know that a function is being called inside another one
        foreach(var opcode in SdtScheme.Opcodes)
        {
            StringBuilder sb = new();

            //Now it is time to prepare the actual line for the current opcode
            switch (opcode.Name)
            {
                case "}": case "else":                  //Some standard C functions don't have any parenthesis for parameters
                    {
                        sb.Append(opcode.Name);
                        break;
                    }
                case "return":                          //Standard C function that has no parenthesis but has an ending comma
                    {
                        sb.Append(opcode.Name + ";");
                        break;
                    }
                case "goto":                            //The standard 'goto' statement includes the name of the label without any space
                    {
                        sb.Append(opcode.Name + " " + opcode.Parameters[0] + ";");
                        break;
                    }
                case "Label":                           //The labels that the 'goto' statements only have their name written (standard C practice)
                    {
                        sb.Append(opcode.Parameters[0] + ":");
                        break;
                    }
                default:
                    {
                        sb.Append(opcode.Name + "(");                       //First comes the opcode name and its respective parenthesis for the parameters
                        foreach (string parameter in opcode.Parameters)     //Now write all of the given paramters with their respective trail commas
                            sb.Append(parameter + ", ");
                        if (opcode.Parameters.Count >= 1)
                            sb.Remove(sb.Length - 2, 2);                    //Remove the empty space and the command of the last parameter, because there aren't going to be anymore
                        if (opcode.Name == "if" || opcode.Name == "else" || opcode.Name == "while" || opcode.Name == "DebugIF")
                            sb.Append(')');                                 //Close the parenthesis of the parameters
                        else
                            sb.Append(");");                                //Add a comma to the end of the function
                        break;
                    }
            }

            //After creating the current line, it is important to add the necessary indentation,
            //and prepare the value of indentation for the next line
            switch (opcode.Name)
            {
                case "}":
                    {
                        tabSpacing--;
                        sb.Insert(0, new string('\t', tabSpacing));
                        break;
                    }
                case "if": case "else": case "while": case "DebugIF":
                    {
                        sb.Insert(0, new string('\t', tabSpacing));
                        sb.AppendLine();

                        sb.Append(new string('\t', tabSpacing));    //Start a new line with the corresponding '{' (the game does not feature this as an opcode)
                        sb.Append('{');
                        tabSpacing++;
                        break;
                    }
                case "Label":
                    {
                        //Labels don't have any tab spacing, they are a special case
                        break;
                    }
                default:
                    {
                        sb.Insert(0, new string('\t', tabSpacing));
                        break;
                    }
            }
                
            sdtLines.Add(sb.ToString());
        }
        return sdtLines.ToArray();
    }

    /// <summary>
    /// Parse the array of the compiled SDT, in order to obtain an arbitrary string parameter.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <returns>The value itself or the index in the corresponding array of flags.</returns>
    /// <exception cref="InvalidDataException">The given type does not exist.</exception>
    private static string GetStringParameter(byte[] inputFile, ref int currentOffset, Encoding encoding)
    {
        string parameter;

        switch(inputFile[currentOffset++])
        {
            case 0x8:
                {
                    parameter = GetEncryptedString(inputFile, ref currentOffset, encoding);
                    break;
                }
            case 0x9:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = "SI[" + value + "]";
                    break;
                }
            case 0xA:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = "SG[" + value + "]";
                    break;
                }
            case 0xB:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = "ST[" + value + "]";
                    break;
                }
            case 0xD:
                {
                    string index = GetNumericParameter(inputFile, ref currentOffset);
                    parameter = "SI[" + index + "]";
                    break;
                }
            case 0xE:
                {
                    string index = GetNumericParameter(inputFile, ref currentOffset);
                    parameter = "SG[" + index + "]";
                    break;
                }
            case 0xF:
                {
                    string index = GetNumericParameter(inputFile, ref currentOffset);
                    parameter = "ST[" + index + "]";
                    break;
                }
            default:
                    throw new InvalidDataException("There's an invalid type of opcode in offset " + (currentOffset - 1));
        }
        return parameter;
    }

    /// <summary>
    /// The game encrypts the strings with a pretty basic XOR, this decrypts the given string.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <param name="encoding">The encoding used for the string.</param>
    /// <returns>The decrypted string.</returns>
    private static string GetEncryptedString(byte[] inputFile, ref int currentOffset, Encoding encoding)
    {
        List<byte> labelName_Raw = [];
        while(inputFile[currentOffset] != 0xFF)
            labelName_Raw.Add((byte)(inputFile[currentOffset++] ^ 0xFF));

        currentOffset++; //Skip the 0xFF terminator byte

        return encoding.GetString(labelName_Raw.ToArray());
    }

    /// <summary>
    /// Parse the array of the compiled SDT, in order to obtain an arbitrary numeric value.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <returns>The value itself or the index in the corresponding array of flags.</returns>
    /// <exception cref="InvalidDataException">The given type does not exist.</exception>
    private static string GetNumericParameter(byte[] inputFile, ref int currentOffset)
    {
        string parameter;

        switch(inputFile[currentOffset++])
        {
            case 0x0:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = value.ToString();
                    break;
                }
            case 0x1:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = "DI[" + value + "]";
                    break;
                }
            case 0x2:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = "DG[" + value + "]";
                    break;
                }
            case 0x3:
                {
                    int value = BinaryPrimitives.ReadInt32LittleEndian(
                        inputFile.AsSpan(currentOffset, 4));
                    currentOffset += 4;

                    parameter = "DT[" + value + "]";
                    break;
                }
            case 0x5:
                {
                    string index = GetNumericParameter(inputFile, ref currentOffset);
                    parameter = "DI[" + index + "]";
                    break;
                }
            case 0x6:
                {
                    string index = GetNumericParameter(inputFile, ref currentOffset);
                    parameter = "DG[" + index + "]";
                    break;
                }
            case 0x7:
                {
                    string index = GetNumericParameter(inputFile, ref currentOffset);
                    parameter = "DT[" + index + "]";
                    break;
                }
            default:
                throw new InvalidDataException("Invalid type of opcode in offset " + (currentOffset - 1));
        }

        return parameter;
    }

    /// <summary>
    /// Parse the array of the compiled SDT, in order to obtain the type of flag and its
    /// respective slot. This is for the DI, DG and DT flags.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <returns>The index in the corresponding array of flags.</returns>
    /// <exception cref="InvalidDataException">The given type of flag does not exist.</exception>
    private static string GetFlagSlot_DX(byte[] inputFile, ref int currentOffset)
    {
        string parameter;

        switch(inputFile[currentOffset++])
        {
            case 0x1:
                {
                    ushort value = BinaryPrimitives.ReadUInt16LittleEndian(
                        inputFile.AsSpan(currentOffset, 2));    //For some reason, the game only reads this value as an ushort
                    currentOffset += 4;

                    parameter = "DI[" + value + "]";
                    break;
                }
            case 0x2:
                {
                    ushort value = BinaryPrimitives.ReadUInt16LittleEndian(
                        inputFile.AsSpan(currentOffset, 2));    //For some reason, the game only reads this value as an ushort
                    currentOffset += 4;

                    parameter = "DG[" + value + "]";
                    break;
                }
            case 0x3:
                {
                    ushort value = BinaryPrimitives.ReadUInt16LittleEndian(
                        inputFile.AsSpan(currentOffset, 2));    //For some reason, the game only reads this value as an ushort
                    currentOffset += 4;

                    parameter = "DT[" + value + "]";
                    break;
                }
            case 0x5:
                {
                    parameter = "DI[" + GetNumericParameter(inputFile, ref currentOffset) + "]";
                    break;
                }
            case 0x6:
                {
                    parameter = "DG[" + GetNumericParameter(inputFile, ref currentOffset) + "]";
                    break;
                }
            case 0x7:
                {
                    parameter = "DT[" + GetNumericParameter(inputFile, ref currentOffset) + "]";
                    break;
                }
            default:
                throw new InvalidDataException("Invalid type of flag in offset " + (currentOffset - 1));
        }
        return parameter;
    }

    /// <summary>
    /// Parse the array of the compiled SDT, in order to obtain the type of flag and its
    /// respective slot. This is for the SI, SG and ST flags.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <returns>The index in the corresponding array of flags.</returns>
    /// <exception cref="InvalidDataException">The given type of flag does not exist.</exception>
    private static string GetFlagSlot_SX(byte[] inputFile, ref int currentOffset)
    {
        string parameter;

        switch(inputFile[currentOffset++])
        {
            case 0x9:
                {
                    ushort value = BinaryPrimitives.ReadUInt16LittleEndian(
                        inputFile.AsSpan(currentOffset, 2));    //For some reason, the game only reads this value as an ushort
                    currentOffset += 4;

                    parameter = "SI[" + value + "]";
                    break;
                }
            case 0xA:
                {
                    ushort value = BinaryPrimitives.ReadUInt16LittleEndian(
                        inputFile.AsSpan(currentOffset, 2));    //For some reason, the game only reads this value as an ushort
                    currentOffset += 4;

                    parameter = "SG[" + value + "]";
                    break;
                }
            case 0xB:
                {
                    ushort value = BinaryPrimitives.ReadUInt16LittleEndian(
                        inputFile.AsSpan(currentOffset, 2));    //For some reason, the game only reads this value as an ushort
                    currentOffset += 4;

                    parameter = "ST[" + value + "]";
                    break;
                }
            case 0xD:
                {
                    parameter = "SI[" + GetNumericParameter(inputFile, ref currentOffset) + "]";
                    break;
                }
            case 0xE:
                {
                    parameter = "SG[" + GetNumericParameter(inputFile, ref currentOffset) + "]";
                    break;
                }
            case 0xF:
                {
                    parameter = "ST[" + GetNumericParameter(inputFile, ref currentOffset) + "]";
                    break;
                }
            default:
                throw new InvalidDataException("Invalid type of flag in offset " + (currentOffset - 1));
        }
        return parameter;
    }

    /// <summary>
    /// Function used to generate if and while conditions, allowing for nested operands.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <returns>String with the encapsulated conditions.</returns>
    private static string EvaluateCondition(byte[] inputFile, ref int currentOffset)
    {
        List<string> conditions = []; // Each comparison or standalone operand
        List<string> joins = [];  // Joins are basically the "&&" (AND) and "||" (OR) between each group of conditions

        byte boundaryOperator;
        do
        {
            string operand_1 = ReadConditionalOperand(inputFile, ref currentOffset);   //First get the nested conditions, or the first value in the comparison
            byte operator_ = inputFile[currentOffset++];    //Get the type of operator: relational (1-6) or boundary (0/7/8)
            
            string condition;   //Store as a string tha particular "if" condition
            byte closingOperator;

            if (operator_ >= 0x1 && operator_ <= 0x6)   //Relational comparison closes this group: (operand_1 <operator> operand_2)
            {
                string operand_2 = ReadConditionalOperand(inputFile, ref currentOffset);   //Now get the second value, or the nested conditions inside this operand
                condition = operand_1 + ' ' + GetRelationalOperator(operator_) + ' ' +  operand_2; //Write the condition (with empty spaces)
                closingOperator = inputFile[currentOffset++]; //The actual boundary byte (0/7/8)
            }
            else    //No relational operator attached, so the operand is treated as a standalone boolean
            {
                condition = operand_1;
                closingOperator = operator_;
            }

            conditions.Add(condition);
            boundaryOperator = closingOperator;

            if (boundaryOperator == 0x7) joins.Add("&&");   //AND join
            else if (boundaryOperator == 0x8) joins.Add("||");  //OR join
            //If the boundaryOperator is 0x00, it's the terminator
        }
        while(boundaryOperator != 0x0); //Keep looping until we the the terminator operator

        var finalCondition = new StringBuilder(conditions[0]);  //Prepare the string that will contain all of the conditions (first add the first condition to the list)
        for (int i = 1; i < conditions.Count; i++)
            finalCondition.Append(' ').Append(joins[i - 1]).Append(' ').Append(conditions[i]);  //Include a space in between conditions for the joins

        return finalCondition.ToString();

    }

    /// <summary>
    /// Function used to obtain the arithmetic expression from "[] = [+-*/%&|^] Num" opcodes.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <returns>String with the encapsulated conditions.</returns>
    private static string EvaluateArithmeticExpression(byte[] inputFile, ref int currentOffset)
    {
        //The first thing to do is to read every (operand, operator) pair into flat lists.
        var operands = new List<string>();
        var operators = new List<byte>();

        byte boundaryOperator;
        do
        {
            string operand = ReadArithmeticOperand(inputFile, ref currentOffset);
            operands.Add(operand);
            byte operator_ = inputFile[currentOffset++];
            operators.Add(operator_);

            boundaryOperator = operator_;
        }
        while (boundaryOperator != 0x0);

        var finalArithmeticExpression = new StringBuilder(operands[0]);
        for (int i = 0; i < operators.Count - 1; i++)  // The last entry in the operators array is always the 0 terminator
            finalArithmeticExpression.Append(' ').Append(GetArithmeticOperator(operators[i])).Append(' ').Append(operands[i + 1]);

        return finalArithmeticExpression.ToString();
    }
    
    /// <summary>
    /// For the if and while statements, it is needed to check if the condition is nested or not.
    /// </summary>
    /// <returns>The value itself or the nested condition.</returns>
    private static string ReadConditionalOperand(byte[] inputFile, ref int currentOffset)
    {
        bool isNestedCondition = inputFile[currentOffset++] == 0x1;

        return isNestedCondition
            ? "(" + EvaluateCondition(inputFile, ref currentOffset) + ")"
            : GetNumericParameter(inputFile, ref currentOffset);
    }

    /// <summary>
    /// For the "[] = [+-*/%&|^] Num" opcodes, it is needed to check if the arithmetic expression is nested or not.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where the parsed byte is.</param>
    /// <returns></returns>
    private static string ReadArithmeticOperand(byte[] inputFile, ref int currentOffset)
    {
        bool isNestedOperation = inputFile[currentOffset++] == 0x1;

        return isNestedOperation
            ? "(" + EvaluateArithmeticExpression(inputFile, ref currentOffset) + ")"
            : GetNumericParameter(inputFile, ref currentOffset);
    }
    
    /// <summary>
    /// Gets the corresponding arithmetic operator according to the given byte.
    /// </summary>
    /// <returns>The C operator as a string.</returns>
    /// <exception cref="InvalidDataException">The given operator is not a valid one.</exception>
    private static string GetArithmeticOperator(byte operator_) => operator_ switch
    {
        0x3 => "*",
        0x4 => "/",
        0x5 => "%",
        0x6 => "&",
        0x7 => "|",
        0x8 => "^",
        0x1 => "+",
        0x2 => "-",
        _ => throw new InvalidDataException("Unknown arithmetic operator: " + operator_),
    };

    /// <summary>
    /// Gets the corresponding relational operator according to the given byte.
    /// </summary>
    /// <returns>The C operator as a string.</returns>
    /// <exception cref="InvalidDataException">The given operator is not a valid one.</exception>
    private static string GetRelationalOperator(byte operator_) => operator_ switch
    {
        0x1 => "==",
        0x2 => "!=",
        0x3 => "<",
        0x4 => ">",
        0x5 => "<=",
        0x6 => ">=",
        _ => throw new InvalidDataException("Unknown relational operator: " + operator_),
    };

    /// <summary>
    /// Gets the Virtual-Key code constant as a string.
    /// </summary>
    /// <param name="vk_code">Virtual-Key code as a byte.</param>
    /// <returns>The Virtual-Key constant a string.</returns>
    /// <exception cref="InvalidDataException">The given byte is either for an OEM Virtual-Key or is simply invalid.</exception>
    private static string GetVirtualKeyCode_Constant(byte vk_code) => vk_code switch
    {
        0x01 => "VK_LBUTTON",
        0x02 => "VK_RBUTTON",
        0x03 => "VK_CANCEL",
        0x04 => "VK_MBUTTON",
        0x05 => "VK_XBUTTON1",
        0x06 => "VK_XBUTTON2",
        //0x07: reserved
        0x08 => "VK_BACK",
        0x09 => "VK_TAB",
        //0x0A-0x0B: reserved
        0x0C => "VK_CLEAR",
        0x0D => "VK_RETURN",
        //0x0E-0x0F: undefined
        0x10 => "VK_SHIFT",
        0x11 => "VK_CONTROL",
        0x12 => "VK_MENU",
        0x13 => "VK_PAUSE",
        0x14 => "VK_CAPITAL",
        0x15 => "VK_KANA",
        //0x16: undefined
        0x17 => "VK_JUNJA",
        0x18 => "VK_FINAL",
        0x19 => "VK_KANJI",
        //0x1A: undefined
        0x1B => "VK_ESCAPE",
        0x1C => "VK_CONVERT",
        0x1D => "VK_NONCONVERT",
        0x1E => "VK_ACCEPT",
        0x1F => "VK_MODECHANGE",
        0x20 => "VK_SPACE",
        0x21 => "VK_PRIOR",
        0x22 => "VK_NEXT",
        0x23 => "VK_END",
        0x24 => "VK_HOME",
        0x25 => "VK_LEFT",
        0x26 => "VK_UP",
        0x27 => "VK_RIGHT",
        0x28 => "VK_DOWN",
        0x29 => "VK_SELECT",
        0x2A => "VK_PRINT",
        0x2B => "VK_EXECUTE",
        0x2C => "VK_SNAPSHOT",
        0x2D => "VK_INSERT",
        0x2E => "VK_DELETE",
        0x2F => "VK_HELP",
        0x30 => "VK_0",
        0x31 => "VK_1",
        0x32 => "VK_2",
        0x33 => "VK_3",
        0x34 => "VK_4",
        0x35 => "VK_5",
        0x36 => "VK_6",
        0x37 => "VK_7",
        0x38 => "VK_8",
        0x39 => "VK_9",
        //0x3A-0x40: undefined
        0x41 => "VK_A",
        0x42 => "VK_B",
        0x43 => "VK_C",
        0x44 => "VK_D",
        0x45 => "VK_E",
        0x46 => "VK_F",
        0x47 => "VK_G",
        0x48 => "VK_H",
        0x49 => "VK_I",
        0x4A => "VK_J",
        0x4B => "VK_K",
        0x4C => "VK_L",
        0x4D => "VK_M",
        0x4E => "VK_N",
        0x4F => "VK_O",
        0x50 => "VK_P",
        0x51 => "VK_Q",
        0x52 => "VK_R",
        0x53 => "VK_S",
        0x54 => "VK_T",
        0x55 => "VK_U",
        0x56 => "VK_V",
        0x57 => "VK_W",
        0x58 => "VK_X",
        0x59 => "VK_Y",
        0x5A => "VK_Z",
        0x5B => "VK_LWIN",
        0x5C => "VK_RWIN",
        0x5D => "VK_APPS",
        //0x5E: reserved
        0x5F => "VK_SLEEP",
        0x60 => "VK_NUMPAD0",
        0x61 => "VK_NUMPAD1",
        0x62 => "VK_NUMPAD2",
        0x63 => "VK_NUMPAD3",
        0x64 => "VK_NUMPAD4",
        0x65 => "VK_NUMPAD5",
        0x66 => "VK_NUMPAD6",
        0x67 => "VK_NUMPAD7",
        0x68 => "VK_NUMPAD8",
        0x69 => "VK_NUMPAD9",
        0x6A => "VK_MULTIPLY",
        0x6B => "VK_ADD",
        0x6C => "VK_SEPARATOR",
        0x6D => "VK_SUBTRACT",
        0x6E => "VK_DECIMAL",
        0x6F => "VK_DIVIDE",
        0x70 => "VK_F1",
        0x71 => "VK_F2",
        0x72 => "VK_F3",
        0x73 => "VK_F4",
        0x74 => "VK_F5",
        0x75 => "VK_F6",
        0x76 => "VK_F7",
        0x77 => "VK_F8",
        0x78 => "VK_F9",
        0x79 => "VK_F10",
        0x7A => "VK_F11",
        0x7B => "VK_F12",
        0x7C => "VK_F13",
        0x7D => "VK_F14",
        0x7E => "VK_F15",
        0x7F => "VK_F16",
        0x80 => "VK_F17",
        0x81 => "VK_F18",
        0x82 => "VK_F19",
        0x83 => "VK_F20",
        0x84 => "VK_F21",
        0x85 => "VK_F22",
        0x86 => "VK_F23",
        0x87 => "VK_F24",
        //0x88-0x8F: reserved
        0x90 => "VK_NUMLOCK",
        0x91 => "VK_SCROLL",
        //0x92-0x96: OEM specific
        //0x97-0x9F: unassigned
        0xA0 => "VK_LSHIFT",
        0xA1 => "VK_RSHIFT",
        0xA2 => "VK_LCONTROL",
        0xA3 => "VK_RCONTROL",
        0xA4 => "VK_LMENU",
        0xA5 => "VK_RMENU",
        0xA6 => "VK_BROWSER_BACK",
        0xA7 => "VK_BROWSER_FORWARD",
        0xA8 => "VK_BROWSER_REFRESH",
        0xA9 => "VK_BROWSER_STOP",
        0xAA => "VK_BROWSER_SEARCH",
        0xAB => "VK_BROWSER_FAVORITES",
        0xAC => "VK_BROWSER_HOME",
        0xAD => "VK_VOLUME_MUTE",
        0xAE => "VK_VOLUME_DOWN",
        0xAF => "VK_VOLUME_UP",
        0xB0 => "VK_MEDIA_NEXT_TRACK",
        0xB1 => "VK_MEDIA_PREV_TRACK",
        0xB2 => "VK_MEDIA_STOP",
        0xB3 => "VK_MEDIA_PLAY_PAUSE",
        0xB4 => "VK_LAUNCH_MAIL",
        0xB5 => "VK_LAUNCH_MEDIA_SELECT",
        0xB6 => "VK_LAUNCH_APP1",
        0xB7 => "VK_LAUNCH_APP2",
        //0xB8-0xB9: reserved
        0xBA => "VK_OEM_1",         //Varies per keyboard region
        0xBB => "VK_OEM_PLUS",      //'+' '='
        0xBC => "VK_OEM_COMMA",     //','
        0xBD => "VK_OEM_MINUS",     //'-'
        0xBE => "VK_OEM_PERIOD",    //'.'
        0xBF => "VK_OEM_2",         //Varies per keyboard region
        0xC0 => "VK_OEM_3",         //Varies per keyboard region
        0xC3 => "VK_GAMEPAD_A",
        0xC4 => "VK_GAMEPAD_B",
        0xC5 => "VK_GAMEPAD_X",
        0xC6 => "VK_GAMEPAD_Y",
        0xC7 => "VK_GAMEPAD_RIGHT_SHOULDER",
        0xC8 => "VK_GAMEPAD_LEFT_SHOULDER",
        0xC9 => "VK_GAMEPAD_LEFT_TRIGGER",
        0xCA => "VK_GAMEPAD_RIGHT_TRIGGER",
        0xCB => "VK_GAMEPAD_DPAD_UP",
        0xCC => "VK_GAMEPAD_DPAD_DOWN",
        0xCD => "VK_GAMEPAD_DPAD_LEFT",
        0xCE => "VK_GAMEPAD_DPAD_RIGHT",
        0xCF => "VK_GAMEPAD_MENU",
        0xD0 => "VK_GAMEPAD_VIEW",
        0xD1 => "VK_GAMEPAD_LEFT_THUMBSTICK_BUTTON",
        0xD2 => "VK_GAMEPAD_RIGHT_THUMBSTICK_BUTTON",
        0xD3 => "VK_GAMEPAD_LEFT_THUMBSTICK_UP",
        0xD4 => "VK_GAMEPAD_LEFT_THUMBSTICK_DOWN",
        0xD5 => "VK_GAMEPAD_LEFT_THUMBSTICK_RIGHT",
        0xD6 => "VK_GAMEPAD_LEFT_THUMBSTICK_LEFT",
        0xD7 => "VK_GAMEPAD_RIGHT_THUMBSTICK_UP",
        0xD8 => "VK_GAMEPAD_RIGHT_THUMBSTICK_DOWN",
        0xD9 => "VK_GAMEPAD_RIGHT_THUMBSTICK_RIGHT",
        0xDA => "VK_GAMEPAD_RIGHT_THUMBSTICK_LEFT",
        0xDB => "VK_OEM_4",         //Varies per keyboard region
        0xDC => "VK_OEM_5",         //Varies per keyboard region
        0xDD => "VK_OEM_6",         //Varies per keyboard region
        0xDE => "VK_OEM_7",         //Varies per keyboard region
        0xDF => "VK_OEM_8",         //Varies per keyboard region
        //0xE0: reserved
        //0xE1: OEM specific
        0xE2 => "VK_OEM_102",       //Varies per keyboard region
        //0xE3-0xE4: OEM specific
        0xE5 => "VK_PROCESSKEY",
        //0xE6: OEM specific
        0xE7 => "VK_PACKET",
        //0xE8: unassigned
        //0xE9-0xF5: OEM specific
        0xF6 => "VK_ATTN",
        0xF7 => "VK_CRSEL",
        0xF8 => "VK_EXSEL",
        0xF9 => "VK_EREOF",
        0xFA => "VK_PLAY",
        0xFB => "VK_ZOOM",
        0xFC => "VK_NONAME",
        0xFD => "VK_PA1",
        0xFE => "VK_OEM_CLEAR",
        _ => throw new InvalidDataException("Not a valid Virtual-Key code (or OEM specific one): " + vk_code),
    };

    /// <summary>
    /// The engine sometimes might have to parse an opcode that has an indefinite amount of strings, and to do that
    /// it checks if there's a string terminator (0xFF) right after the previous parameter.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where the parsed byte is.</param>
    /// <returns>False is the next byte is 0xFF, true if otherwise.</returns>
    /// <remarks>It advances the current offset by 1 byte if there aren't more available strings.</remarks>
    private static bool CheckIfMoreStringsAreRemaining(byte[] inputFile, ref int currentOffset)
    {
        if (inputFile[currentOffset] != 0xFF)
            return true;
        else
        {
            currentOffset++;            //Skip the 0xFF byte
            return false;
        }
    }

    /// <summary>
    /// For the opcodes that implement the vsprintf function, the game does use a function of its own,
    /// but in reality when checking the code it just implements GetNumericParameter and GetStringParameter.
    /// </summary>
    /// <param name="inputFile">The compiled SDT file.</param>
    /// <param name="currentOffset">The offset where to start parsing values.</param>
    /// <param name="encoding">The encoding used for the string.</param>
    /// <returns>The index or the actual value stored as a parameter.</returns>
    /// <exception cref="InvalidDataException">The type of parameter is invalid.</exception>
    private static string GetVSprintFParameter(byte[] inputFile, ref int currentOffset, Encoding encoding)
    {
        switch (inputFile[currentOffset])   //Don't advance the offset because that will be done on the called functions
        {
            case 0x0: case 0x1: case 0x2: case 0x3: case 0x5: case 0x6: case 0x7:
                {
                    return GetNumericParameter(inputFile, ref currentOffset);
                }
            case 0x8: case 0x9: case 0xA: case 0xB: case 0xD: case 0xE: case 0xF:
                {
                    return GetStringParameter(inputFile, ref currentOffset, encoding);
                }
            default:
                throw new InvalidDataException("The given opcode type at offset " + currentOffset + " is invalid.");
        }
    }

    /// <summary>
    /// Obtain the name of a desired label in the label list.
    /// </summary>
    /// <param name="listLabels">List of labels obtained from the SDT file.</param>
    /// <param name="desiredOffset">Amount of bytes to cross from the beginning of the label list region to reach the desired label offset.</param>
    /// <param name="encoding">The encoding used for the string.</param>
    /// <returns></returns>
    /// <exception cref="InvalidDataException">A valid offset for a label was not found.</exception>
    /// <remarks>The original function from the engine what does obtain is the offset of said label to make the proper jump.</remarks> 
    private static string GetNameLabelList(List<SDT_Label> listLabels, int desiredOffset, Encoding encoding)
    {
        int bytesCrossed = 0;                           //Count how many bytes we have crossed from the label list      
        string labelName = "";
        foreach (SDT_Label label in listLabels)
        {
            bytesCrossed += encoding.GetByteCount(label.Name);
            bytesCrossed++;                             //Add the null terminator (0xFF)
            if (desiredOffset == bytesCrossed)
            {
                labelName = label.Name;
                break;
            }
            bytesCrossed += 4;                          //Each offset is 4 bytes long
        }
        if (labelName != "")
            return labelName;
        else
            throw new InvalidDataException("Label not found that its offset resides at position " + (desiredOffset + 20) + ".");  //We add the initial 20 bytes to make it absolute
    }
}