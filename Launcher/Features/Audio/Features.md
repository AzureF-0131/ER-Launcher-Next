# 音频工具 · Audio tools

## WAV 剪辑

1. 打开本地 WAV，或把一个文件拖入波形区。没有现成文件时，点击「示例」即可试用。
2. 拖动选中范围，拖动边缘微调，也可以输入起点和终点秒数。滚轮围绕指针缩放，右键拖动平移。放大到毫秒以下时标尺直接显示采样帧编号，从 0 算起。
3. 根据需要合并为单声道、倒放、调节 0–400% 增益，设置淡入淡出毫秒数。选区包括起点，不包括终点。波形显示原音频，试听和导出才应用效果。
4. 「低音量试听」只播放处理好的选区。导出新 WAV 时保留设置的增益。若采样超出可表示范围，导出之前会提示削波。
5. 选区或效果有未导出的改动时，底部会出现星号。替换音频或关闭窗口前，启动器会询问是否导出新的 WAV。

支持 RIFF/WAVE 整数 PCM（格式编号 1），8、16、24 或 32 位，8–96 kHz，单声道或双声道，最多 120 秒、48 MiB。浮点、压缩和 WAVE_FORMAT_EXTENSIBLE 不在支持范围内。导入 24 或 32 位时保留高 16 位。导出为原采样率的 16 位整数 PCM，不复制输入元数据。

## 提示音音序

- 四组原创预设，支持插入、复制、删除、排序和整段上下移调。选中列表中的音符可查看对应波形、频率及拍长。撤销和重做最多保留 48 次修改。
- 每个音符独立设置音高（C2–C7 或休止）、拍数（四分之一至四拍）、音量与音色。可选正弦、柔和三角波、风铃或木琴。整段设置每分钟 40–240 拍、总音量和每拍发声时间比例。默认总音量为 18%。
- 最多 64 个音符，最长 24 秒。超时仍可继续编辑或另存音序。试听与 WAV 导出使用整段音序，输出为 44.1 kHz 单声道 16 位 PCM。
- 另存为独立的 `.ermchime` 文件可以继续编辑。修改后切换预设、打开其他音序或关闭页面时会先提示保存。

点击「低音量试听」才会播放，试听振幅为导出时的 20%。点击「停止」、修改内容、隐藏页面或开始另一段试听，都会结束当前试听。两项工具都不会更改系统音量或覆盖现有文件。

## WAV clip editor

Open a WAV file, drop it onto the waveform, or choose **Sample**. Drag to select, adjust either edge or enter exact start and end times. The selection includes the start frame and excludes the end. Zoom with the wheel and pan by dragging with the right button. At high magnification the ruler shows zero-based frame numbers.

The plot shows the source. Preview and export apply trimming, optional mono mixing and reversal, 0–400% gain and fades in milliseconds to the selection. Export warns about clipping. An asterisk marks changes to the selection or effects. If you have pending changes, the launcher offers to export a new WAV before replacing the source or closing the window.

The decoder reads RIFF/WAVE integer PCM format 1, 8/16/24/32-bit, 8–96 kHz, mono or stereo, up to 120 seconds and 48 MiB. Floating point, compressed and extensible formats are unsupported. Conversion keeps the high 16 bits of 24/32-bit samples. Output is a new 16-bit PCM WAV at the original sample rate without source metadata.

## Chime sequencer

Start with one of four original presets. Insert, duplicate, delete, reorder or transpose notes and undo or redo up to 48 edits. Selecting a note highlights its time span. Choose a pitch (C2–C7 or rest), duration (¼–4 beats), level and voice (sine, soft triangle, bell, wood). Set tempo (40–240 BPM), master level (18% by default) and gate, the sounding fraction of each note.

A sequence holds up to 64 notes. Longer than 24 seconds, it remains editable and can be saved, but preview and WAV export are disabled. Save a new `.ermchime` file to resume editing later. Changes trigger a save prompt before replacing or closing the sequence. Preview and export use the full sequence, rendered as mono 44.1 kHz 16-bit PCM.

Both tools only play audio when you click **Quiet preview**. Preview scales the exported amplitude to 20%. Click **Stop**, edit the sound, hide the page or start another preview to stop the current preview. Neither tool changes system volume or overwrites existing files.
