namespace Journey.Core.Domain;

public enum ChapterKind { Call, Training, Transfer, Home, Custom }

public enum PersonRole { Companion, Leader, Member, Family, Other }

public enum ChapterPersonRole { Companion, Trainer, Trainee, Leader, Other }

public enum MediaKind { Photo, Video, Audio }

public enum LocationSource { None, Exif, Takeout, Track, AreaByDate, Manual }

public enum MediaSource { Inbox, Picker, Takeout, Letter, Manual }

/// <summary>Who may see an item. Enforced by the exporter, not just the UI.</summary>
public enum Visibility { Public, Family, Private }

public enum LetterMediaRole { Cover, Inline, Gallery }

public enum ImportJobKind { Inbox, Picker, Takeout, Letter, DerivedImages, MapDownload, Export }

public enum ImportJobStatus { Queued, Running, Succeeded, Failed, Cancelled }
