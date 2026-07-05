namespace BTQMS.Application.DTOs;

public record ProductImageDto(
    int      ImageId,
    int      VariantId,
    string   BlobUrl,
    int      SortOrder,
    bool     IsPrimary,
    DateTime UploadedAt
);

public record ReorderImagesRequest(
    List<ImageSortOrderItem> Items
);

public record ImageSortOrderItem(
    int ImageId,
    int SortOrder
);
